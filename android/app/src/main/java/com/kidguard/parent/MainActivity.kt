package com.kidguard.parent

import android.app.Activity
import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.widget.*
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import org.json.JSONArray
import org.json.JSONObject
import kotlin.concurrent.thread

/**
 * Мобильный клиент KidGuard для родителей (Android).
 * - Одноразовое подключение по QR-коду (камера).
 * - Синхронизация по запросу через домашний Wi-Fi или Интернет.
 * - Управление паузой, базой игровых сайтов одной кнопкой, программами, расписанием (разрешить/запретить) и журналом.
 */
class MainActivity : AppCompatActivity() {
    private val prefs by lazy { getSharedPreferences("kidguard_parent", MODE_PRIVATE) }
    private var device: PairedDevice? = null
    private var state: JSONObject? = null
    private lateinit var content: LinearLayout
    private lateinit var statusText: TextView

    private val qrLauncher = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { res ->
        if (res.resultCode == Activity.RESULT_OK) {
            val raw = res.data?.getStringExtra("qr") ?: return@registerForActivityResult
            pairWithQr(raw)
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        loadSavedDevice()

        val root = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setBackgroundColor(Color.parseColor("#F4F6FA")) }
        val header = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            setBackgroundColor(Color.parseColor("#1C2B42"))
            setPadding(32, 36, 32, 36)
            addView(TextView(this@MainActivity).apply {
                text = "🛡 KidGuard Родитель"
                setTextColor(Color.WHITE); textSize = 19f; layoutParams = LinearLayout.LayoutParams(0, -2, 1f)
            })
            addView(Button(this@MainActivity).apply { text = "🔄"; setOnClickListener { syncNow() } })
            addView(Button(this@MainActivity).apply { text = "📷 QR"; setOnClickListener { openQrScanner() } })
            addView(Button(this@MainActivity).apply { text = "📋"; setOnClickListener { showPasteDialog() } })
        }
        statusText = TextView(this).apply { setPadding(32, 18, 32, 12); textSize = 14f; setTextColor(Color.parseColor("#606874")) }
        val scroll = ScrollView(this).apply { layoutParams = LinearLayout.LayoutParams(-1, 0, 1f) }
        content = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(28, 12, 28, 40) }
        scroll.addView(content)
        root.addView(header); root.addView(statusText); root.addView(scroll)
        setContentView(root)

        if (device != null) syncNow() else renderUnpaired()
    }

    private fun loadSavedDevice() {
        val raw = prefs.getString("device", null) ?: return
        try { device = PairedDevice.fromJson(JSONObject(raw)) } catch (_: Exception) {}
    }

    private fun saveDevice(d: PairedDevice) {
        device = d
        prefs.edit().putString("device", d.toJson().toString()).apply()
    }

    private fun openQrScanner() {
        qrLauncher.launch(Intent(this, QrScanActivity::class.java))
    }

    private fun pairWithQr(raw: String) {
        statusText.text = "Подключение по одноразовому QR-коду…"
        thread {
            try {
                val (dev, via) = SyncClient.pair(raw, "Телефон родителя (${android.os.Build.MODEL})")
                runOnUiThread {
                    saveDevice(dev)
                    Toast.makeText(this, "Подключено к «${dev.name}» через $via", Toast.LENGTH_LONG).show()
                    syncNow()
                }
            } catch (e: Exception) {
                runOnUiThread {
                    statusText.text = "Ошибка подключения: ${e.message}"
                    AlertDialog.Builder(this).setTitle("Ошибка").setMessage(e.message).setPositiveButton("OK", null).show()
                }
            }
        }
    }

    private fun syncNow() {
        val d = device ?: run { renderUnpaired(); return }
        statusText.text = "Синхронизация с «${d.name}» (Wi-Fi / Интернет)…"
        sendRpc(JSONObject().put("action", "get_state"))
    }

    private fun sendRpc(payload: JSONObject) {
        val d = device ?: return
        thread {
            try {
                val (res, via) = SyncClient.call(d, payload)
                runOnUiThread {
                    saveDevice(d)
                    state = res
                    statusText.text = "✅ ${d.name} · связь: $via"
                    renderDashboard()
                }
            } catch (e: Exception) {
                runOnUiThread { statusText.text = "⚠ Нет связи: ${e.message}" }
            }
        }
    }

    private fun showPasteDialog() {
        val input = EditText(this).apply { hint = "{\"v\":1,...}"; minLines = 3 }
        AlertDialog.Builder(this)
            .setTitle("Paste Pairing Code")
            .setView(input)
            .setPositiveButton("Connect") { _, _ ->
                val raw = input.text.toString().trim()
                if (raw.isNotEmpty()) pairWithQr(raw)
            }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun renderUnpaired() {
        content.removeAllViews()
        statusText.text = "Child PC not paired yet"
        content.addView(TextView(this).apply {
            text = "Open KidGuard on the child's PC → Remote Access → QR Code for Parent Phone (Android), then scan or paste the one-time code below."
            textSize = 16f; setPadding(0, 16, 0, 24)
        })
        content.addView(Button(this).apply {
            text = "📷 Scan One-Time QR Code"
            setOnClickListener { openQrScanner() }
        })
        content.addView(Button(this).apply {
            text = "📋 Paste Pairing Code"
            setOnClickListener { showPasteDialog() }
        })
    }

    private fun renderDashboard() {
        val st = state ?: return
        content.removeAllViews()

        // 1. Пауза и статус
        val paused = st.optBoolean("paused", false)
        content.addView(card(if (paused) "#FFF4CE" else "#DEF4DC",
            if (paused) "⏸ Пауза до ${st.optString("pauseUntil")}" else "✅ Защита включена",
            "Игры сейчас: ${if (st.optBoolean("gameTimeNow")) "разрешены" else "запрещены"} · Сайты: ${if (st.optBoolean("sitesAllowedNow")) "разрешены" else "запрещены"}"
        ).apply {
            addView(row(
                btn("⏸ 1ч") { sendRpc(JSONObject().put("action", "pause").put("hours", 1)) },
                btn("⏸ 3ч") { sendRpc(JSONObject().put("action", "pause").put("hours", 3)) },
                btn("▶ Возобновить") { sendRpc(JSONObject().put("action", "pause").put("hours", 0)) }
            ))
        })

        // 2. Игровые сайты одной кнопкой
        val pm = st.optInt("gamingSitesPackMode", 1)
        content.addView(card(
            if (pm == 0) "#FDE7E9" else if (pm == 1) "#FFF4CE" else "#DEF4DC",
            when (pm) { 0 -> "⛔ Все игровые сайты ЗАПРЕЩЕНЫ"; 1 -> "🕒 Игровые сайты ПО РАСПИСАНИЮ"; else -> "✅ Игровые сайты РАЗРЕШЕНЫ" },
            "Встроенная база (браузерные, флеш, .io, онлайн-игры, магазины, издатели)"
        ).apply {
            addView(row(
                btn("⛔ Запретить") { sendRpc(JSONObject().put("action", "set_pack").put("mode", 0)) },
                btn("🕒 Расписание") { sendRpc(JSONObject().put("action", "set_pack").put("mode", 1)) },
                btn("✅ Разрешить") { sendRpc(JSONObject().put("action", "set_pack").put("mode", 2)) }
            ))
        })

        // 3. Расписание (быстрое добавление запрета Пн-Вт 09:00-18:00 и список)
        val sched = st.optJSONArray("schedule") ?: JSONArray()
        val schedCard = card("#FFFFFF", "🕒 Расписание (${sched.length()})", "Нажмите на правило, чтобы удалить; кнопка ниже добавляет запрет")
        for (i in 0 until sched.length()) {
            val s = sched.getJSONObject(i)
            val label = (if (s.optBoolean("isBlock")) "⛔ Запретить" else "✅ Разрешить") +
                " · ${fmtMin(s.optInt("fromMin"))}–${fmtMin(s.optInt("toMin"))}"
            schedCard.addView(btn(label) {
                val arr = JSONArray()
                for (j in 0 until sched.length()) if (j != i) arr.put(sched.getJSONObject(j))
                sendRpc(JSONObject().put("action", "set_config").put("schedule", arr))
            })
        }
        schedCard.addView(btn("➕ Запретить Пн–Вт 09:00–18:00 (игры и сайты)") {
            val arr = JSONArray(sched.toString())
            arr.put(JSONObject().put("daysMask", 3).put("fromMin", 9 * 60).put("toMin", 18 * 60).put("isBlock", true).put("target", 0))
            sendRpc(JSONObject().put("action", "set_config").put("schedule", arr))
        })
        content.addView(schedCard)

        // 4. Программы
        val apps = st.optJSONArray("apps") ?: JSONArray()
        val appCard = card("#FFFFFF", "🎮 Программы и игры (${apps.length()})", "Нажмите на программу, чтобы сменить режим")
        for (i in 0 until apps.length()) {
            val a = apps.getJSONObject(i)
            val m = a.optInt("mode")
            val icon = if (m == 0) "⛔" else if (m == 1) "🕒" else "✅"
            appCard.addView(btn("$icon ${a.optString("name")}") {
                val arr = JSONArray(apps.toString())
                arr.getJSONObject(i).put("mode", (m + 1) % 3)
                sendRpc(JSONObject().put("action", "set_config").put("apps", arr))
            })
        }
        content.addView(appCard)

        // 5. Журнал
        val log = st.optJSONArray("journal") ?: JSONArray()
        val logCard = card("#FFFFFF", "📋 Последние события", "")
        for (i in 0 until minOf(log.length(), 15)) {
            val j = log.getJSONObject(i)
            logCard.addView(TextView(this).apply { text = "${j.optString("time")} · ${j.optString("user")}: ${j.optString("text")}"; textSize = 13f; setPadding(0, 6, 0, 6) })
        }
        content.addView(logCard)
    }

    private fun fmtMin(m: Int) = "%02d:%02d".format((m / 60) % 24, m % 60)

    private fun card(hex: String, title: String, subtitle: String) = LinearLayout(this).apply {
        orientation = LinearLayout.VERTICAL
        setBackgroundColor(Color.parseColor(hex))
        setPadding(28, 24, 28, 24)
        layoutParams = LinearLayout.LayoutParams(-1, -2).apply { bottomMargin = 20 }
        addView(TextView(this@MainActivity).apply { text = title; textSize = 16f; setTextColor(Color.parseColor("#1C1C1E")) })
        if (subtitle.isNotBlank()) addView(TextView(this@MainActivity).apply { text = subtitle; textSize = 13f; setTextColor(Color.parseColor("#606874")); setPadding(0, 4, 0, 12) })
    }

    private fun row(vararg views: android.view.View) = LinearLayout(this).apply {
        orientation = LinearLayout.HORIZONTAL
        views.forEach { addView(it, LinearLayout.LayoutParams(0, -2, 1f)) }
    }

    private fun btn(label: String, onClick: () -> Unit) = Button(this).apply { text = label; isAllCaps = false; setOnClickListener { onClick() } }
}
