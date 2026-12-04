package com.drewdidit.fieldkit

import android.annotation.SuppressLint
import android.content.Context
import android.os.Bundle
import android.webkit.JavascriptInterface
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebView
import android.webkit.WebViewClient
import androidx.activity.ComponentActivity
import androidx.webkit.WebViewAssetLoader
import com.journeyapps.barcodescanner.ScanContract
import com.journeyapps.barcodescanner.ScanOptions
import org.json.JSONObject
import java.io.File
import java.io.IOException
import java.util.concurrent.Executors

/**
 * FieldKit Mobile: the screens are a small web page bundled in the app (assets/web), shown
 * in a WebView that loads nothing from the internet. This activity does what the page can't:
 * scan the pairing code, keep the pairing, and fetch stockpiles from FieldKit on the PC.
 */
class MainActivity : ComponentActivity() {
    private lateinit var web: WebView
    private val worker = Executors.newSingleThreadExecutor()
    private val prefs by lazy { getSharedPreferences("fieldkit", Context.MODE_PRIVATE) }
    private val cache by lazy { File(filesDir, "stockpiles.json") }

    private val scanner = registerForActivityResult(ScanContract()) { result ->
        val text = result.contents ?: return@registerForActivityResult
        pairWith(text)
    }

    @SuppressLint("SetJavaScriptEnabled")
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val assets = WebViewAssetLoader.Builder().addPathHandler("/assets/", WebViewAssetLoader.AssetsPathHandler(this)).build()
        web = WebView(this).apply {
            setBackgroundColor(android.graphics.Color.BLACK)
            settings.javaScriptEnabled = true
            settings.allowFileAccess = false
            settings.allowContentAccess = false
            webViewClient = object : WebViewClient() {
                override fun shouldInterceptRequest(view: WebView, request: WebResourceRequest): WebResourceResponse? =
                    assets.shouldInterceptRequest(request.url)
                // The page never leaves the app.
                override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest) = request.url.host != "appassets.androidplatform.net"
            }
            addJavascriptInterface(Bridge(), "FieldKitApp")
        }
        setContentView(web)
        web.loadUrl("https://appassets.androidplatform.net/assets/web/index.html")
    }

    override fun onResume() {
        super.onResume()
        js("window.fk && window.fk.resumed()")
    }

    override fun onDestroy() {
        worker.shutdownNow()
        super.onDestroy()
    }

    private fun pairing(): Pairing? = prefs.getString("pairing", null)?.let { Pairing.parse(it) }

    private fun pairWith(link: String) {
        val p = Pairing.parse(link)
        if (p == null) {
            js("window.fk.paired(false, ${JSONObject.quote("That isn't a FieldKit pairing code.")})")
            return
        }
        prefs.edit().putString("pairing", link.trim()).remove("host").apply()
        js("window.fk.paired(true, ${JSONObject.quote(p.pc)})")
        sync()
    }

    private fun sync() {
        val p = pairing() ?: return
        worker.execute {
            val outcome = try {
                val (json, host) = Link.get(p, "/fkm/v1/stockpiles", prefs.getString("host", null))
                prefs.edit().putString("host", host).apply()
                val wrapped = JSONObject().put("receivedAt", System.currentTimeMillis()).put("data", JSONObject(json)).toString()
                cache.writeText(wrapped)
                "window.fk.synced(${JSONObject.quote(wrapped)})"
            } catch (e: NotPairedException) {
                "window.fk.failed('unpaired', ${JSONObject.quote(p.pc)})"
            } catch (e: IOException) {
                "window.fk.failed('unreachable', ${JSONObject.quote(p.pc)})"
            } catch (e: org.json.JSONException) {
                "window.fk.failed('unreadable', ${JSONObject.quote(p.pc)})"
            }
            runOnUiThread { js(outcome) }
        }
    }

    private fun js(script: String) {
        if (::web.isInitialized) web.evaluateJavascript(script, null)
    }

    /** What the page may ask for. Every method only reads or changes this app's own pairing. */
    inner class Bridge {
        @JavascriptInterface fun state(): String {
            val p = pairing()
            return JSONObject()
                .put("paired", p != null)
                .put("pc", p?.pc ?: "")
                .put("cached", if (cache.exists()) cache.readText() else "")
                .toString()
        }
        @JavascriptInterface fun scan() = runOnUiThread {
            scanner.launch(ScanOptions().setDesiredBarcodeFormats(ScanOptions.QR_CODE).setPrompt("Scan the code in FieldKit on your PC").setBeepEnabled(false).setOrientationLocked(false))
        }
        @JavascriptInterface fun pair(link: String) = runOnUiThread { pairWith(link) }
        @JavascriptInterface fun sync() = runOnUiThread { this@MainActivity.sync() }
        @JavascriptInterface fun unpair() = runOnUiThread {
            prefs.edit().clear().apply(); cache.delete()
            js("window.fk.paired(false, '')")
        }
    }
}
