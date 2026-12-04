package com.drewdidit.fieldkit

import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLDecoder
import java.util.Base64
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

/** What the QR code in FieldKit holds: fieldkit://pair?v=1&k=KEY&p=PORT&h=IP,IP&n=PC NAME */
data class Pairing(val key: ByteArray, val hosts: List<String>, val port: Int, val pc: String) {
    companion object {
        fun parse(link: String): Pairing? {
            val text = link.trim()
            if (!text.startsWith("fieldkit://pair?")) return null
            val query = text.substringAfter('?').split('&').mapNotNull {
                val i = it.indexOf('=')
                if (i <= 0) null else it.substring(0, i) to URLDecoder.decode(it.substring(i + 1), "UTF-8")
            }.toMap()
            if (query["v"] != "1") return null
            val key = try { Link.fromB64Url(query["k"] ?: return null) } catch (e: IllegalArgumentException) { return null }
            if (key.size != 32) return null
            val port = query["p"]?.toIntOrNull()?.takeIf { it in 1..65535 } ?: return null
            val hosts = (query["h"] ?: "").split(',').map { it.trim() }.filter { isPrivateIPv4(it) }
            if (hosts.isEmpty()) return null
            return Pairing(key, hosts, port, query["n"]?.takeIf { it.isNotBlank() } ?: "your PC")
        }

        /** Only home-network addresses: the phone never sends a request to the internet. */
        fun isPrivateIPv4(host: String): Boolean {
            val parts = host.split('.').map { it.toIntOrNull() ?: return false }
            if (parts.size != 4 || parts.any { it !in 0..255 }) return false
            return parts[0] == 10 || (parts[0] == 172 && parts[1] in 16..31) || (parts[0] == 192 && parts[1] == 168)
        }
    }

    override fun equals(other: Any?) = other is Pairing && key.contentEquals(other.key) && hosts == other.hosts && port == other.port && pc == other.pc
    override fun hashCode() = key.contentHashCode()
}

class NotPairedException : IOException("This phone isn't paired with FieldKit anymore")

/**
 * The phone side of FieldKit's mobile link (see MobileLink.cs in FieldKit.Core): requests are
 * signed with the pairing key, replies come back encrypted with it.
 */
object Link {
    fun derive(pairingKey: ByteArray): Pair<ByteArray, ByteArray> = hmac(pairingKey, "fkm1 mac".toByteArray()) to hmac(pairingKey, "fkm1 enc".toByteArray())

    fun sign(macKey: ByteArray, method: String, path: String, time: Long): String =
        b64Url(hmac(macKey, "fkm1\n$method\n$path\n$time".toByteArray()))

    fun open(encKey: ByteArray, sealed: ByteArray, associated: String): ByteArray {
        require(sealed.size >= 28) { "Too short" }
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(encKey, "AES"), GCMParameterSpec(128, sealed, 0, 12))
        cipher.updateAAD(associated.toByteArray())
        return cipher.doFinal(sealed, 12, sealed.size - 12)
    }

    /**
     * GET a FieldKit endpoint ("/fkm/v1/stockpiles"), trying [preferred] first, then each
     * address in the pairing. Returns the decrypted JSON and the address that answered.
     */
    fun get(pairing: Pairing, path: String, preferred: String? = null, now: () -> Long = { System.currentTimeMillis() / 1000 }): Pair<String, String> {
        val (mac, enc) = derive(pairing.key)
        val hosts = listOfNotNull(preferred?.takeIf { it in pairing.hosts }) + pairing.hosts.filter { it != preferred }
        var last: IOException = IOException("No address to try")
        for (host in hosts) {
            val time = now()
            val conn = URL("http", host, pairing.port, path).openConnection() as HttpURLConnection
            try {
                conn.connectTimeout = 3000; conn.readTimeout = 8000
                conn.instanceFollowRedirects = false
                conn.setRequestProperty("X-FK-Time", time.toString())
                conn.setRequestProperty("X-FK-Sig", sign(mac, "GET", path, time))
                when (conn.responseCode) {
                    200 -> {
                        val body = conn.inputStream.use { it.readBytes() }
                        return String(open(enc, body, "$path\n$time"), Charsets.UTF_8) to host
                    }
                    401 -> throw NotPairedException()
                    else -> last = IOException("FieldKit answered ${conn.responseCode}")
                }
            } catch (e: NotPairedException) {
                throw e
            } catch (e: IOException) {
                last = e
            } catch (e: java.security.GeneralSecurityException) {
                last = IOException("Reply couldn't be decrypted", e)
            } finally {
                conn.disconnect()
            }
        }
        throw last
    }

    private fun hmac(key: ByteArray, data: ByteArray): ByteArray = Mac.getInstance("HmacSHA256").run {
        init(SecretKeySpec(key, "HmacSHA256")); doFinal(data)
    }

    fun b64Url(bytes: ByteArray): String = Base64.getUrlEncoder().withoutPadding().encodeToString(bytes)
    fun fromB64Url(text: String): ByteArray = Base64.getUrlDecoder().decode(text)
}
