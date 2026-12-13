package com.kidguard.parent

import android.app.Activity
import android.app.TimePickerDialog
import android.content.Intent
import android.graphics.BitmapFactory
import android.graphics.Color
import android.os.Bundle
import android.util.Base64
import android.view.Gravity
import android.widget.*
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import org.json.JSONArray
import org.json.JSONObject
import kotlin.concurrent.thread

/**
 * Мобильный клиент KidGuard для родителей (Android).
 * - Одноразовое подключение по QR-коду (камера или вставка кода).
 * - Синхронизация по запросу через домашний Wi-Fi или Интернет (AES-256 E2EE).
 * - Скриншот экрана ребёнка по запросу.
 * - Полное управление расписанием: добавление, редактирование, удаление (дни недели, время с/до, разрешить/запретить, игры/сайты).
 * - Управление паузой, базой игровых сайтов (246 доменов) одной кнопкой, программами и журналом.
 */
class MainActivity : AppCompatActivity() {
    private val prefs by lazy { getSharedPreferences("kidguard_parent", MODE_PRIVATE) }
    private val dayNames = arrayOf("Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun")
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
                text = "🛡 KidGuard"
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

    private fun pairWithQr(raw: String) {
        statusText.text = "Pairing via one-time QR code…"
        thread {
            try {
                val (dev, via) = SyncClient.pair(raw, "Parent Phone (${android.os.Build.MODEL})")
                runOnUiThread {
                    saveDevice(dev)
                    Toast.makeText(this, "Paired with ${dev.name} ($via)", Toast.LENGTH_LONG).show()
                    syncNow()
                }
            } catch (e: Exception) {
                runOnUiThread {
                    statusText.text = "Pairing error: ${e.message}"
                    AlertDialog.Builder(this).setTitle("Connection Error").setMessage(e.message).setPositiveButton("OK", null).show()
                }
            }
        }
    }

    private fun syncNow() {
        val d = device ?: run { renderUnpaired(); return }
        statusText.text = "Syncing with ${d.name} (Wi-Fi / Internet)…"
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
                    statusText.text = "✅ ${d.name} · $via"
                    renderDashboard()
                }
            } catch (e: Exception) {
                runOnUiThread { statusText.text = "⚠ Offline: ${e.message}" }
            }
        }
    }

    /** Запрос скриншота экрана ребёнка по запросу. */
    private fun requestScreenshot() {
        val d = device ?: return
        statusText.text = "📸 Capturing screen from ${d.name}…"
        thread {
            try {
                val (res, via) = SyncClient.call(d, JSONObject().put("action", "screenshot"))
                val b64 = res.optString("image", "")
                val time = res.optString("time", "")
                if (b64.isBlank()) throw RuntimeException(res.optString("error", "Empty screenshot"))
                val bytes = Base64.decode(b64, Base64.DEFAULT)
                val bmp = BitmapFactory.decodeByteArray(bytes, 0, bytes.size)
                    ?: throw RuntimeException("Failed to decode image")
                runOnUiThread {
                    statusText.text = "✅ Screenshot received ($time · $via)"
                    val box = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(16, 16, 16, 16) }
                    val img = ImageView(this).apply {
                        setImageBitmap(bmp)
                        adjustViewBounds = true
                        scaleType = ImageView.ScaleType.FIT_CENTER
                        layoutParams = LinearLayout.LayoutParams(-1, -2)
                    }
                    box.addView(img)
                    AlertDialog.Builder(this)
                        .setTitle("📸 ${d.name} ($time)")
                        .setView(box)
                        .setPositiveButton("🔄 Refresh") { _, _ -> requestScreenshot() }
                        .setNegativeButton("Close", null)
                        .show()
                }
            } catch (e: Exception) {
                runOnUiThread {
                    statusText.text = "⚠ Screenshot failed: ${e.message}"
                    AlertDialog.Builder(this).setTitle("Screenshot").setMessage(e.message).setPositiveButton("OK", null).show()
                }
            }
        }
    }

    /** Диалог добавления или редактирования правила расписания. */
    private fun showScheduleDialog(editIndex: Int?) {
        val st = state ?: return
        val sched = st.optJSONArray("schedule") ?: JSONArray()
        val existing = if (editIndex != null && editIndex in 0 until sched.length()) sched.getJSONObject(editIndex) else null

        var isBlock = existing?.optBoolean("isBlock", true) ?: true
        var target = existing?.optInt("target", 0) ?: 0
        var daysMask = existing?.optInt("daysMask", 0x03) ?: 0x03 // Mon-Tue default for block
        var fromMin = existing?.optInt("fromMin", 9 * 60) ?: (9 * 60)
        var toMin = existing?.optInt("toMin", 18 * 60) ?: (18 * 60)

        val lay = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(36, 24, 36, 12) }

        val rg = RadioGroup(this).apply { orientation = RadioGroup.HORIZONTAL }
        val rBlock = RadioButton(this).apply { text = "⛔ Block"; isChecked = isBlock }
        val rAllow = RadioButton(this).apply { text = "✅ Allow"; isChecked = !isBlock }
        rg.addView(rBlock); rg.addView(rAllow)
        lay.addView(rg)

        val spTarget = Spinner(this).apply {
            adapter = ArrayAdapter(this@MainActivity, android.R.layout.simple_spinner_dropdown_item,
                arrayOf("Games & Gaming Sites", "Games only", "Gaming Sites only"))
            setSelection(target.coerceIn(0, 2))
        }
        lay.addView(TextView(this).apply { text = "Applies to:"; setPadding(0, 12, 0, 4) })
        lay.addView(spTarget)

        lay.addView(TextView(this).apply { text = "Days of week:"; setPadding(0, 14, 0, 6) })
        val dayChecks = Array(7) { i ->
            CheckBox(this).apply {
                text = dayNames[i]
                isChecked = (daysMask and (1 shl i)) != 0
            }
        }
        val row1 = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        val row2 = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        for (i in 0..3) row1.addView(dayChecks[i], LinearLayout.LayoutParams(0, -2, 1f))
        for (i in 4..6) row2.addView(dayChecks[i], LinearLayout.LayoutParams(0, -2, 1f))
        lay.addView(row1); lay.addView(row2)

        val quick = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        quick.addView(btn("Mon–Fri") { for (i in 0..6) dayChecks[i].isChecked = i < 5 }, LinearLayout.LayoutParams(0, -2, 1f))
        quick.addView(btn("Sat–Sun") { for (i in 0..6) dayChecks[i].isChecked = i >= 5 }, LinearLayout.LayoutParams(0, -2, 1f))
        quick.addView(btn("All") { for (i in 0..6) dayChecks[i].isChecked = true }, LinearLayout.LayoutParams(0, -2, 1f))
        lay.addView(quick)

        lay.addView(TextView(this).apply { text = "Time range:"; setPadding(0, 14, 0, 6) })
        val timeRow = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        lateinit var bFrom: Button
        lateinit var bTo: Button
        bFrom = btn("From: ${fmtMin(fromMin)}") {
            TimePickerDialog(this, { _, h, m -> fromMin = h * 60 + m; bFrom.text = "From: ${fmtMin(fromMin)}" }, fromMin / 60, fromMin % 60, true).show()
        }
        bTo = btn("To: ${fmtMin(toMin)}") {
            TimePickerDialog(this, { _, h, m -> toMin = h * 60 + m; bTo.text = "To: ${fmtMin(toMin)}" }, toMin / 60, toMin % 60, true).show()
        }
        timeRow.addView(bFrom, LinearLayout.LayoutParams(0, -2, 1f))
        timeRow.addView(bTo, LinearLayout.LayoutParams(0, -2, 1f))
        lay.addView(timeRow)

        val dlg = AlertDialog.Builder(this)
            .setTitle(if (editIndex == null) "Add Schedule Rule" else "Edit Schedule Rule")
            .setView(ScrollView(this).apply { addView(lay) })
            .setPositiveButton("💾 Save") { _, _ ->
                var mask = 0
                for (i in 0..6) if (dayChecks[i].isChecked) mask = mask or (1 shl i)
                if (mask == 0) { Toast.makeText(this, "Select at least one day", Toast.LENGTH_SHORT).show(); return@setPositiveButton }
                val obj = JSONObject()
                    .put("daysMask", mask)
                    .put("fromMin", fromMin)
                    .put("toMin", toMin)
                    .put("isBlock", rBlock.isChecked)
                    .put("target", spTarget.selectedItemPosition)
                val arr = JSONArray(sched.toString())
                if (editIndex != null && editIndex in 0 until arr.length()) arr.put(editIndex, obj)
                else arr.put(obj)
                sendRpc(JSONObject().put("action", "set_config").put("schedule", arr))
            }
            .setNegativeButton("Cancel", null)

        if (editIndex != null) {
            dlg.setNeutralButton("🗑 Delete") { _, _ ->
                val arr = JSONArray()
                for (j in 0 until sched.length()) if (j != editIndex) arr.put(sched.getJSONObject(j))
                sendRpc(JSONObject().put("action", "set_config").put("schedule", arr))
            }
        }
        dlg.show()
    }

    private fun renderUnpaired() {
        content.removeAllViews()
        statusText.text = "Child PC not paired yet"
        content.addView(TextView(this).apply {
            text = "Open KidGuard on the child's PC → Remote Access → QR Code for Parent Phone (Android), then scan or paste the one-time code below."
            textSize = 16f; setPadding(0, 16, 0, 24)
        })
        content.addView(Button(this).apply { text = "📷 Scan One-Time QR Code"; setOnClickListener { openQrScanner() } })
        content.addView(Button(this).apply { text = "📋 Paste Pairing Code"; setOnClickListener { showPasteDialog() } })
    }

    private fun renderDashboard() {
        val st = state ?: return
        content.removeAllViews()

        // 1. Статус, пауза и просмотр экрана
        val paused = st.optBoolean("paused", false)
        content.addView(card(if (paused) "#FFF4CE" else "#DEF4DC",
            if (paused) "⏸ Paused until ${st.optString("pauseUntil")}" else "✅ Protection active",
            "Games now: ${if (st.optBoolean("gameTimeNow")) "allowed" else "blocked"} · Sites: ${if (st.optBoolean("sitesAllowedNow")) "allowed" else "blocked"}"
        ).apply {
            addView(btn("📸 View Child's Screen (Screenshot)") { requestScreenshot() })
            addView(row(
                btn("⏸ 1h") { sendRpc(JSONObject().put("action", "pause").put("hours", 1)) },
                btn("⏸ 3h") { sendRpc(JSONObject().put("action", "pause").put("hours", 3)) },
                btn("▶ Resume") { sendRpc(JSONObject().put("action", "pause").put("hours", 0)) }
            ))
        })

        // 2. Игровые сайты одной кнопкой
        val pm = st.optInt("gamingSitesPackMode", 1)
        content.addView(card(
            if (pm == 0) "#FDE7E9" else if (pm == 1) "#FFF4CE" else "#DEF4DC",
            when (pm) { 0 -> "⛔ Gaming sites (246): ALWAYS BLOCKED"; 1 -> "🕒 Gaming sites (246): BY SCHEDULE"; else -> "✅ Gaming sites (246): ALLOWED" },
            "Built-in pack: browser, Flash, .io, online games, stores, publishers & cloud gaming"
        ).apply {
            addView(row(
                btn("⛔ Block") { sendRpc(JSONObject().put("action", "set_pack").put("mode", 0)) },
                btn("🕒 Schedule") { sendRpc(JSONObject().put("action", "set_pack").put("mode", 1)) },
                btn("✅ Allow") { sendRpc(JSONObject().put("action", "set_pack").put("mode", 2)) }
            ))
        })

        // 3. Расписание: добавление, редактирование и удаление
        val sched = st.optJSONArray("schedule") ?: JSONArray()
        val schedCard = card("#FFFFFF", "🕒 Schedule (${sched.length()})", "Tap a rule to edit or delete it")
        for (i in 0 until sched.length()) {
            val s = sched.getJSONObject(i)
            val tgt = when (s.optInt("target")) { 1 -> "games"; 2 -> "sites"; else -> "games & sites" }
            val label = (if (s.optBoolean("isBlock")) "⛔ Block" else "✅ Allow") +
                " ($tgt): ${daysLabel(s.optInt("daysMask"))}, ${fmtMin(s.optInt("fromMin"))}–${fmtMin(s.optInt("toMin"))}"
            schedCard.addView(btn(label) { showScheduleDialog(i) })
        }
        schedCard.addView(btn("➕ Add Schedule Rule") { showScheduleDialog(null) })
        content.addView(schedCard)

        // 4. Программы
        val apps = st.optJSONArray("apps") ?: JSONArray()
        val appCard = card("#FFFFFF", "🎮 Games & Apps (${apps.length()})", "Tap an app to switch mode")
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
        val logCard = card("#FFFFFF", "📋 Recent Events", "")
        for (i in 0 until minOf(log.length(), 15)) {
            val j = log.getJSONObject(i)
            logCard.addView(TextView(this).apply { text = "${j.optString("time")} · ${j.optString("user")}: ${j.optString("text")}"; textSize = 13f; setPadding(0, 6, 0, 6) })
        }
        content.addView(logCard)
    }

    private fun daysLabel(mask: Int): String {
        if (mask == 0x7F) return "Every day"
        if (mask == 0x1F) return "Mon–Fri"
        if (mask == 0x60) return "Sat, Sun"
        return (0..6).filter { (mask and (1 shl it)) != 0 }.joinToString(", ") { dayNames[it] }.ifEmpty { "—" }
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

    private fun btn(label: String, onClick: () -> Unit) = Button(this).apply {
        text = label; isAllCaps = false; gravity = Gravity.CENTER; setOnClickListener { onClick() }
    }
}
