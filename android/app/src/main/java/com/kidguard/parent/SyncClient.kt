package com.kidguard.parent

import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONObject
import java.net.URLEncoder
import java.util.concurrent.TimeUnit

data class PairedDevice(
    val deviceId: String,
    var name: String,
    var lanUrl: String,
    var relayUrl: String,
    val clientId: String,
    val authToken: String,
    val aesKey: String,
    val role: String,
    var lastTransport: String = ""
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("deviceId", deviceId); put("name", name); put("lanUrl", lanUrl); put("relayUrl", relayUrl)
        put("clientId", clientId); put("authToken", authToken); put("aesKey", aesKey); put("role", role)
        put("lastTransport", lastTransport)
    }

    companion object {
        fun fromJson(o: JSONObject) = PairedDevice(
            o.getString("deviceId"), o.getString("name"), o.optString("lanUrl"), o.optString("relayUrl"),
            o.getString("clientId"), o.getString("authToken"), o.getString("aesKey"), o.optString("role", "parent"),
            o.optString("lastTransport")
        )
    }
}

/**
 * Синхронизация по запросу: сначала пробует местный Wi-Fi (LAN, таймаут 2.5с),
 * при недоступности автоматически переключается на Интернет-релей со сквозным шифрованием.
 */
object SyncClient {
    private val jsonType = "application/json; charset=utf-8".toMediaType()
    private val lanHttp = OkHttpClient.Builder().connectTimeout(5, TimeUnit.SECONDS).readTimeout(14, TimeUnit.SECONDS).build()
    private val relayHttp = OkHttpClient.Builder().connectTimeout(10, TimeUnit.SECONDS).readTimeout(24, TimeUnit.SECONDS).build()

    private fun post(http: OkHttpClient, url: String, body: JSONObject): JSONObject {
        val req = Request.Builder().url(url).post(body.toString().toRequestBody(jsonType)).build()
        http.newCall(req).execute().use { resp ->
            return JSONObject(resp.body?.string() ?: "{}")
        }
    }

    fun pair(qrRaw: String, clientName: String): Pair<PairedDevice, String> {
        val qr = JSONObject(qrRaw.trim())
        val devId = qr.getString("id")
        val code = qr.getString("code")
        val key = qr.getString("key")
        val lan = qr.optString("lan", "")
        val relay = qr.optString("relay", "")

        val inner = JSONObject().apply {
            put("action", "pair")
            put("code", code)
            put("clientName", clientName.ifBlank { "Телефон родителя (Android)" })
        }
        val wire = JSONObject().apply {
            put("pairCode", code)
            put("enc", Crypto.encrypt(inner.toString(), key))
        }

        var env: JSONObject? = null
        var via = ""
        val errs = mutableListOf<String>()
        if (lan.isNotBlank()) {
            try {
                val r = post(lanHttp, lan.trimEnd('/') + "/api/rpc", wire)
                if (r.has("enc")) { env = r; via = "Wi-Fi / LAN" }
                else errs.add("Wi-Fi ($lan): ${r.optString("error", "no response")}")
            } catch (e: Exception) {
                errs.add("Wi-Fi ($lan): ${e.message}")
            }
        }
        if ((env == null || !env.has("enc")) && relay.isNotBlank()) {
            try {
                val url = relay.trimEnd('/') + "/api/relay/" + URLEncoder.encode(devId, "UTF-8") + "/request"
                val r = post(relayHttp, url, wire)
                if (r.has("enc")) { env = r; via = "Internet" }
                else errs.add("Internet ($relay): ${r.optString("error", "no response")}")
            } catch (e: Exception) {
                errs.add("Internet ($relay): ${e.message}")
            }
        }
        if (env == null || !env.has("enc")) {
            throw RuntimeException(if (errs.isNotEmpty()) errs.joinToString("\n") else "Could not reach child PC via Wi-Fi or Internet")
        }
        val res = JSONObject(Crypto.decrypt(env.getString("enc"), key))
        if (!res.optBoolean("ok", false)) throw RuntimeException(res.optString("error", "QR-код отклонён"))

        val dev = PairedDevice(
            deviceId = res.getString("deviceId"),
            name = res.getString("deviceName"),
            lanUrl = lan,
            relayUrl = relay,
            clientId = res.getString("clientId"),
            authToken = res.getString("authToken"),
            aesKey = key,
            role = res.optString("role", "parent"),
            lastTransport = via
        )
        return dev to via
    }

    fun call(dev: PairedDevice, payload: JSONObject): Pair<JSONObject, String> {
        payload.put("clientId", dev.clientId)
        payload.put("authToken", dev.authToken)
        val wire = JSONObject().apply {
            put("clientId", dev.clientId)
            put("enc", Crypto.encrypt(payload.toString(), dev.aesKey))
        }
        var env: JSONObject? = null
        var via = ""
        if (dev.lanUrl.isNotBlank()) {
            try { env = post(lanHttp, dev.lanUrl.trimEnd('/') + "/api/rpc", wire); via = "Wi-Fi / LAN" } catch (_: Exception) {}
        }
        if ((env == null || !env.has("enc")) && dev.relayUrl.isNotBlank()) {
            val url = dev.relayUrl.trimEnd('/') + "/api/relay/" + URLEncoder.encode(dev.deviceId, "UTF-8") + "/request"
            env = post(relayHttp, url, wire)
            via = "Интернет"
        }
        if (env == null || !env.has("enc")) {
            throw RuntimeException(env?.optString("error", "")?.ifBlank { null } ?: "Компьютер недоступен")
        }
        val res = JSONObject(Crypto.decrypt(env.getString("enc"), dev.aesKey))
        if (!res.optBoolean("ok", false)) throw RuntimeException(res.optString("error", "Ошибка ответа"))
        dev.lastTransport = via
        res.optString("deviceName", "").takeIf { it.isNotBlank() }?.let { dev.name = it }
        return res to via
    }
}
