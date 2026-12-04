package com.drewdidit.fieldkit

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class LinkTest {
    // The same values as MobileLinkVectorTests in FieldKit's tests (made independently in Python).
    private val key = "AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA"
    private val sig = "G7bFxGCGZ_rIRquvXlAl_tIDhnl3ZM1B7b3_lAOITPk"
    private val box = "ZGVmZ2hpamtsbW5vWD2K9leW88nAc57Tzt2S3tAqSXka5uEx36aZe9pl9K57VDAPiEo"

    @Test fun matchesFieldKitsSignatureAndEncryption() {
        val (mac, enc) = Link.derive(Link.fromB64Url(key))
        assertEquals(sig, Link.sign(mac, "GET", "/fkm/v1/stockpiles", 1_800_000_000))
        assertEquals("{\"v\":1,\"pc\":\"Test PC\"}", String(Link.open(enc, Link.fromB64Url(box), "/fkm/v1/hello\n1800000000")))
    }

    @Test(expected = javax.crypto.AEADBadTagException::class) fun refusesATamperedReply() {
        val (_, enc) = Link.derive(Link.fromB64Url(key))
        Link.open(enc, Link.fromB64Url(box), "/fkm/v1/hello\n1800000001")
    }

    @Test fun readsThePairingCode() {
        val p = Pairing.parse("fieldkit://pair?v=1&k=$key&p=47811&h=192.168.1.20,8.8.8.8,10.0.0.5&n=Drew%27s%20PC")!!
        assertArrayEquals(Link.fromB64Url(key), p.key)
        assertEquals(listOf("192.168.1.20", "10.0.0.5"), p.hosts) // never an internet address
        assertEquals(47811, p.port)
        assertEquals("Drew's PC", p.pc)
    }

    @Test fun refusesOtherCodes() {
        assertNull(Pairing.parse("https://example.com"))
        assertNull(Pairing.parse("fieldkit://pair?v=2&k=$key&p=47811&h=192.168.1.20"))
        assertNull(Pairing.parse("fieldkit://pair?v=1&k=short&p=47811&h=192.168.1.20"))
        assertNull(Pairing.parse("fieldkit://pair?v=1&k=$key&p=47811&h=8.8.8.8"))
        assertTrue(Pairing.isPrivateIPv4("172.16.0.1"))
    }
}
