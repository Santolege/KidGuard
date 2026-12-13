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
import java.util.Locale
import kotlin.concurrent.thread

/**
 * KidGuard Parent Client for Android (EN / RU / UK).
 * - Live language switcher (English / Русский / Українська) in header.
 * - One-time QR pairing (camera scan or paste code).
 * - On-demand sync over local Wi-Fi or Internet Relay (AES-256 E2EE).
 * - On-demand child screen viewer (JPEG screenshot).
 * - Full schedule editor (add, edit, delete Allow/Block rules).
 */
class MainActivity : AppCompatActivity() {
    private val prefs by lazy { getSharedPreferences("kidguard_parent", MODE_PRIVATE) }
    private var lang: String = "en"
    private var device: PairedDevice? = null
    private var state: JSONObject? = null
    private lateinit var content: LinearLayout
    private lateinit var statusText: TextView
    private lateinit var langBtn: Button

    private val qrLauncher = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { res ->
        if (res.resultCode == Activity.RESULT_OK) {
            val raw = res.data?.getStringExtra("qr") ?: return@registerForActivityResult
            pairWithQr(raw)
        }
    }

    private fun t(en: String, ru: String, uk: String) = when (lang) { "ru" -> ru; "uk" -> uk; else -> en }

    private fun dayNames() = when (lang) {
        "ru" -> arrayOf("Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс")
        "uk" -> arrayOf("Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Нд")
        else -> arrayOf("Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun")
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val defLang = Locale.getDefault().language.lowercase()
        lang = prefs.getString("lang", null) ?: when {
            defLang.startsWith("uk") || defLang.startsWith("ua") -> "uk"
            defLang.startsWith("ru") -> "ru"
            else -> "en"
        }
        loadSavedDevice()

        val root = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setBackgroundColor(Color.parseColor("#F4F6FA")) }
        val header = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            setBackgroundColor(Color.parseColor("#1C2B42"))
            setPadding(24, 34, 24, 34)
            addView(TextView(this@MainActivity).apply {
                text = "🛡 KidGuard"
                setTextColor(Color.WHITE); textSize = 18f; layoutParams = LinearLayout.LayoutParams(0, -2, 1f)
            })
            langBtn = Button(this@MainActivity).apply {
                text = lang.uppercase()
                setOnClickListener { showLangPicker() }
            }
            addView(langBtn)
            addView(Button(this@MainActivity).apply { text = "🔄"; setOnClickListener { syncNow() } })
            addView(Button(this@MainActivity).apply { text = "📷"; setOnClickListener { openQrScanner() } })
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

    private fun showLangPicker() {
        val items = arrayOf("English (EN)", "Русский (RU)", "Українська (UK)")
        val codes = arrayOf("en", "ru", "uk")
        val cur = codes.indexOf(lang).coerceAtLeast(0)
        AlertDialog.Builder(this)
            .setTitle(t("Language", "Язык", "Мова"))
            .setSingleChoiceItems(items, cur) { dlg, which ->
                lang = codes[which]
                prefs.edit().putString("lang", lang).apply()
                langBtn.text = lang.uppercase()
                dlg.dismiss()
                if (state != null) renderDashboard() else renderUnpaired()
            }
            .show()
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
            .setTitle(t("Paste Pairing Code", "Вставить код подключения", "Вставити код підключення"))
            .setView(input)
            .setPositiveButton(t("Connect", "Подключить", "Підключити")) { _, _ ->
                val raw = input.text.toString().trim()
                if (raw.isNotEmpty()) pairWithQr(raw)
            }
            .setNegativeButton(t("Cancel", "Отмена", "Скасувати"), null)
            .show()
    }

    private fun pairWithQr(raw: String) {
        statusText.text = t("Pairing via one-time QR code…", "Подключение по одноразовому QR-коду…", "Підключення за одноразовим QR-кодом…")
        thread {
            try {
                val (dev, via) = SyncClient.pair(raw, "Parent Phone (${android.os.Build.MODEL})")
                runOnUiThread {
                    saveDevice(dev)
                    Toast.makeText(this, t("Paired with ${dev.name} ($via)", "Подключено к ${dev.name} ($via)", "Підключено до ${dev.name} ($via)"), Toast.LENGTH_LONG).show()
                    syncNow()
                }
            } catch (e: Exception) {
                runOnUiThread {
                    statusText.text = t("Pairing error: ", "Ошибка подключения: ", "Помилка підключення: ") + e.message
                    AlertDialog.Builder(this).setTitle(t("Error", "Ошибка", "Помилка")).setMessage(e.message).setPositiveButton("OK", null).show()
                }
            }
        }
    }

    private fun syncNow() {
        val d = device ?: run { renderUnpaired(); return }
        statusText.text = t("Syncing with ${d.name}…", "Синхронизация с ${d.name}…", "Синхронізація з ${d.name}…")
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
                runOnUiThread { statusText.text = t("⚠ Offline: ", "⚠ Нет связи: ", "⚠ Немає зв’язку: ") + e.message }
            }
        }
    }

    private fun requestScreenshot() {
        val d = device ?: return
        statusText.text = t("📸 Capturing screen from ${d.name}…", "📸 Запрос скриншота с ${d.name}…", "📸 Запит скріншоту з ${d.name}…")
        thread {
            try {
                val (res, via) = SyncClient.call(d, JSONObject().put("action", "screenshot"))
                val b64 = res.optString("image", "")
                val time = res.optString("time", "")
                if (b64.isBlank()) throw RuntimeException(res.optString("error", "Empty screenshot"))
                val bytes = Base64.decode(b64, Base64.DEFAULT)
                val bmp = BitmapFactory.decodeByteArray(bytes, 0, bytes.size) ?: throw RuntimeException("Decode failed")
                runOnUiThread {
                    statusText.text = "✅ ${t("Screenshot", "Скриншот", "Скріншот")} ($time · $via)"
                    val box = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(16, 16, 16, 16) }
                    val img = ImageView(this).apply {
                        setImageBitmap(bmp); adjustViewBounds = true; scaleType = ImageView.ScaleType.FIT_CENTER
                        layoutParams = LinearLayout.LayoutParams(-1, -2)
                    }
                    box.addView(img)
                    AlertDialog.Builder(this)
                        .setTitle("📸 ${d.name} ($time)")
                        .setView(box)
                        .setPositiveButton(t("🔄 Refresh", "🔄 Обновить", "🔄 Оновити")) { _, _ -> requestScreenshot() }
                        .setNegativeButton(t("Close", "Закрыть", "Закрити"), null)
                        .show()
                }
            } catch (e: Exception) {
                runOnUiThread {
                    statusText.text = "⚠ ${e.message}"
                    AlertDialog.Builder(this).setTitle(t("Screenshot", "Скриншот", "Скріншот")).setMessage(e.message).setPositiveButton("OK", null).show()
                }
            }
        }
    }

    private fun showScheduleDialog(editIndex: Int?) {
        val st = state ?: return
        val sched = st.optJSONArray("schedule") ?: JSONArray()
        val existing = if (editIndex != null && editIndex in 0 until sched.length()) sched.getJSONObject(editIndex) else null

        val isBlock = existing?.optBoolean("isBlock", true) ?: true
        val target = existing?.optInt("target", 0) ?: 0
        val daysMask = existing?.optInt("daysMask", 0x03) ?: 0x03
        var fromMin = existing?.optInt("fromMin", 9 * 60) ?: (9 * 60)
        var toMin = existing?.optInt("toMin", 18 * 60) ?: (18 * 60)
        val dn = dayNames()

        val lay = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(36, 24, 36, 12) }

        val rg = RadioGroup(this).apply { orientation = RadioGroup.HORIZONTAL }
        val rBlock = RadioButton(this).apply { text = t("⛔ Block", "⛔ Запретить", "⛔ Заборонити"); isChecked = isBlock }
        val rAllow = RadioButton(this).apply { text = t("✅ Allow", "✅ Разрешить", "✅ Дозволити"); isChecked = !isBlock }
        rg.addView(rBlock); rg.addView(rAllow)
        lay.addView(rg)

        val spTarget = Spinner(this).apply {
            adapter = ArrayAdapter(this@MainActivity, android.R.layout.simple_spinner_dropdown_item, arrayOf(
                t("Games & Gaming Sites", "Игры и игровые сайты", "Ігри та ігрові сайти"),
                t("Games only", "Только игры", "Лише ігри"),
                t("Gaming Sites only", "Только игровые сайты", "Лише ігрові сайти")
            ))
            setSelection(target.coerceIn(0, 2))
        }
        lay.addView(TextView(this).apply { text = t("Applies to:", "К чему относится:", "Стосується:"); setPadding(0, 12, 0, 4) })
        lay.addView(spTarget)

        lay.addView(TextView(this).apply { text = t("Days of week:", "Дни недели:", "Дні тижня:"); setPadding(0, 14, 0, 6) })
        val dayChecks = Array(7) { i -> CheckBox(this).apply { text = dn[i]; isChecked = (daysMask and (1 shl i)) != 0 } }
        val row1 = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        val row2 = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        for (i in 0..3) row1.addView(dayChecks[i], LinearLayout.LayoutParams(0, -2, 1f))
        for (i in 4..6) row2.addView(dayChecks[i], LinearLayout.LayoutParams(0, -2, 1f))
        lay.addView(row1); lay.addView(row2)

        val quick = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        quick.addView(btn(t("Mon–Fri", "Будни", "Будні")) { for (i in 0..6) dayChecks[i].isChecked = i < 5 }, LinearLayout.LayoutParams(0, -2, 1f))
        quick.addView(btn(t("Sat–Sun", "Вых.", "Вих.")) { for (i in 0..6) dayChecks[i].isChecked = i >= 5 }, LinearLayout.LayoutParams(0, -2, 1f))
        quick.addView(btn(t("All", "Все", "Усі")) { for (i in 0..6) dayChecks[i].isChecked = true }, LinearLayout.LayoutParams(0, -2, 1f))
        lay.addView(quick)

        lay.addView(TextView(this).apply { text = t("Time range:", "Время:", "Час:"); setPadding(0, 14, 0, 6) })
        val timeRow = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        lateinit var bFrom: Button
        lateinit var bTo: Button
        bFrom = btn("${t("From", "С", "З")}: ${fmtMin(fromMin)}") {
            TimePickerDialog(this, { _, h, m -> fromMin = h * 60 + m; bFrom.text = "${t("From", "С", "З")}: ${fmtMin(fromMin)}" }, fromMin / 60, fromMin % 60, true).show()
        }
        bTo = btn("${t("To", "До", "До")}: ${fmtMin(toMin)}") {
            TimePickerDialog(this, { _, h, m -> toMin = h * 60 + m; bTo.text = "${t("To", "До", "До")}: ${fmtMin(toMin)}" }, toMin / 60, toMin % 60, true).show()
        }
        timeRow.addView(bFrom, LinearLayout.LayoutParams(0, -2, 1f))
        timeRow.addView(bTo, LinearLayout.LayoutParams(0, -2, 1f))
        lay.addView(timeRow)

        val dlg = AlertDialog.Builder(this)
            .setTitle(if (editIndex == null) t("Add Schedule Rule", "Добавить правило", "Додати правило") else t("Edit Schedule Rule", "Изменить правило", "Змінити правило"))
            .setView(ScrollView(this).apply { addView(lay) })
            .setPositiveButton(t("💾 Save", "💾 Сохранить", "💾 Зберегти")) { _, _ ->
                var mask = 0
                for (i in 0..6) if (dayChecks[i].isChecked) mask = mask or (1 shl i)
                if (mask == 0) { Toast.makeText(this, t("Select at least one day", "Выберите хотя бы один день", "Оберіть хоча б один день"), Toast.LENGTH_SHORT).show(); return@setPositiveButton }
                val obj = JSONObject().put("daysMask", mask).put("fromMin", fromMin).put("toMin", toMin).put("isBlock", rBlock.isChecked).put("target", spTarget.selectedItemPosition)
                val arr = JSONArray(sched.toString())
                if (editIndex != null && editIndex in 0 until arr.length()) arr.put(editIndex, obj) else arr.put(obj)
                sendRpc(JSONObject().put("action", "set_config").put("schedule", arr))
            }
            .setNegativeButton(t("Cancel", "Отмена", "Скасувати"), null)

        if (editIndex != null) {
            dlg.setNeutralButton(t("🗑 Delete", "🗑 Удалить", "🗑 Видалити")) { _, _ ->
                val arr = JSONArray()
                for (j in 0 until sched.length()) if (j != editIndex) arr.put(sched.getJSONObject(j))
                sendRpc(JSONObject().put("action", "set_config").put("schedule", arr))
            }
        }
        dlg.show()
    }

    private fun renderUnpaired() {
        content.removeAllViews()
        statusText.text = t("Child PC not paired yet", "Компьютер ребёнка ещё не подключён", "Комп’ютер дитини ще не підключено")
        content.addView(TextView(this).apply {
            text = t(
                "Open KidGuard on the child's PC → Remote Access → QR Code for Parent Phone (Android), then scan or paste the one-time code below.",
                "Откройте KidGuard на компьютере ребёнка → «Удалённый доступ» → «QR-код для телефона родителя», затем отсканируйте или вставьте одноразовый код ниже.",
                "Відкрийте KidGuard на комп’ютері дитини → «Віддалений доступ» → «QR-код для телефону батьків», потім відскануйте або вставте одноразовий код нижче."
            )
            textSize = 16f; setPadding(0, 16, 0, 24)
        })
        content.addView(Button(this).apply { text = t("📷 Scan One-Time QR Code", "📷 Сканировать QR-код", "📷 Сканувати QR-код"); setOnClickListener { openQrScanner() } })
        content.addView(Button(this).apply { text = t("📋 Paste Pairing Code", "📋 Вставить код подключения", "📋 Вставити код підключення"); setOnClickListener { showPasteDialog() } })
    }

    private fun renderDashboard() {
        val st = state ?: return
        content.removeAllViews()

        val paused = st.optBoolean("paused", false)
        content.addView(card(if (paused) "#FFF4CE" else "#DEF4DC",
            if (paused) "${t("⏸ Paused until", "⏸ Пауза до", "⏸ Пауза до")} ${st.optString("pauseUntil")}" else t("✅ Protection active", "✅ Защита включена", "✅ Захист увімкнено"),
            "${t("Games", "Игры", "Ігри")}: ${if (st.optBoolean("gameTimeNow")) t("allowed", "можно", "можна") else t("blocked", "запрещены", "заборонені")} · ${t("Sites", "Сайты", "Сайти")}: ${if (st.optBoolean("sitesAllowedNow")) t("allowed", "можно", "можна") else t("blocked", "запрещены", "заборонені")}"
        ).apply {
            addView(btn(t("📸 View Child's Screen", "📸 Экран ребёнка (скриншот)", "📸 Екран дитини (скріншот)")) { requestScreenshot() })
            addView(row(
                btn(t("⏸ 1h", "⏸ 1ч", "⏸ 1г")) { sendRpc(JSONObject().put("action", "pause").put("hours", 1)) },
                btn(t("⏸ 3h", "⏸ 3ч", "⏸ 3г")) { sendRpc(JSONObject().put("action", "pause").put("hours", 3)) },
                btn(t("▶ Resume", "▶ Возобновить", "▶ Відновити")) { sendRpc(JSONObject().put("action", "pause").put("hours", 0)) }
            ))
        })

        val pm = st.optInt("gamingSitesPackMode", 1)
        content.addView(card(
            if (pm == 0) "#FDE7E9" else if (pm == 1) "#FFF4CE" else "#DEF4DC",
            when (pm) {
                0 -> t("⛔ Gaming sites (246): ALWAYS BLOCKED", "⛔ Игровые сайты (246): ЗАПРЕЩЕНЫ", "⛔ Ігрові сайти (246): ЗАБОРОНЕНІ")
                1 -> t("🕒 Gaming sites (246): BY SCHEDULE", "🕒 Игровые сайты (246): ПО РАСПИСАНИЮ", "🕒 Ігрові сайти (246): ЗА РОЗКЛАДОМ")
                else -> t("✅ Gaming sites (246): ALLOWED", "✅ Игровые сайты (246): РАЗРЕШЕНЫ", "✅ Ігрові сайти (246): ДОЗВОЛЕНІ")
            },
            t("Built-in pack: browser, Flash, .io, online games, stores & publishers", "Встроенная база: браузерные, флеш, .io, онлайн-игры, магазины и издатели", "Вбудована база: браузерні, флеш, .io, онлайн-ігри, магазини та видавці")
        ).apply {
            addView(row(
                btn(t("⛔ Block", "⛔ Запретить", "⛔ Заборонити")) { sendRpc(JSONObject().put("action", "set_pack").put("mode", 0)) },
                btn(t("🕒 Schedule", "🕒 Расписание", "🕒 Розклад")) { sendRpc(JSONObject().put("action", "set_pack").put("mode", 1)) },
                btn(t("✅ Allow", "✅ Разрешить", "✅ Дозволити")) { sendRpc(JSONObject().put("action", "set_pack").put("mode", 2)) }
            ))
        })

        val sched = st.optJSONArray("schedule") ?: JSONArray()
        val schedCard = card("#FFFFFF", "${t("🕒 Schedule", "🕒 Расписание", "🕒 Розклад")} (${sched.length()})", t("Tap a rule to edit or delete", "Нажмите на правило, чтобы изменить или удалить", "Натисніть на правило, щоб змінити або видалити"))
        for (i in 0 until sched.length()) {
            val s = sched.getJSONObject(i)
            val tgt = when (s.optInt("target")) {
                1 -> t("games", "игры", "ігри")
                2 -> t("sites", "сайты", "сайти")
                else -> t("games & sites", "игры и сайты", "ігри та сайти")
            }
            val label = (if (s.optBoolean("isBlock")) t("⛔ Block", "⛔ Запретить", "⛔ Заборонити") else t("✅ Allow", "✅ Разрешить", "✅ Дозволити")) +
                " ($tgt): ${daysLabel(s.optInt("daysMask"))}, ${fmtMin(s.optInt("fromMin"))}–${fmtMin(s.optInt("toMin"))}"
            schedCard.addView(btn(label) { showScheduleDialog(i) })
        }
        schedCard.addView(btn(t("➕ Add Schedule Rule", "➕ Добавить расписание", "➕ Додати розклад")) { showScheduleDialog(null) })
        content.addView(schedCard)

        val apps = st.optJSONArray("apps") ?: JSONArray()
        val appCard = card("#FFFFFF", "${t("🎮 Games & Apps", "🎮 Программы и игры", "🎮 Ігри та програми")} (${apps.length()})", t("Tap an app to switch mode", "Нажмите, чтобы сменить режим", "Натисніть, щоб змінити режим"))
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

        val log = st.optJSONArray("journal") ?: JSONArray()
        val logCard = card("#FFFFFF", t("📋 Recent Events", "📋 Последние события", "📋 Останні події"), "")
        for (i in 0 until minOf(log.length(), 15)) {
            val j = log.getJSONObject(i)
            logCard.addView(TextView(this).apply { text = "${j.optString("time")} · ${j.optString("user")}: ${j.optString("text")}"; textSize = 13f; setPadding(0, 6, 0, 6) })
        }
        content.addView(logCard)
    }

    private fun daysLabel(mask: Int): String {
        if (mask == 0x7F) return t("Every day", "Каждый день", "Щодня")
        if (mask == 0x1F) return t("Mon–Fri", "Будни", "Будні")
        if (mask == 0x60) return t("Sat, Sun", "Выходные", "Вихідні")
        val dn = dayNames()
        return (0..6).filter { (mask and (1 shl it)) != 0 }.joinToString(", ") { dn[it] }.ifEmpty { "—" }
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
