package com.drewdidit.fieldkit

import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Test

/** Against a real FieldKit link: set FIELDKIT_LIVE_PORT to a MobileServer on 127.0.0.1 using the test key. Skipped otherwise. */
class LiveLinkTest {
    @Test fun syncsFromARealFieldKitLink() {
        val port = System.getenv("FIELDKIT_LIVE_PORT")?.toIntOrNull()
        assumeTrue(port != null)
        val pairing = Pairing(ByteArray(32) { (it + 1).toByte() }, listOf("127.0.0.1"), port!!, "E2E-PC")
        val (json, host) = Link.get(pairing, "/fkm/v1/stockpiles")
        assertTrue(json, json.contains("\"town\":\"Kingstone\"") && json.contains("Basic Materials"))
        assertTrue(host == "127.0.0.1")
        val wrong = pairing.copy(key = ByteArray(32))
        try { Link.get(wrong, "/fkm/v1/stockpiles"); throw AssertionError("an unpaired key was answered") } catch (e: NotPairedException) { }
    }
}
