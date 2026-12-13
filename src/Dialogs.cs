using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KidGuard
{
    // ================================================================= правило для программы
    public class RuleEditForm : DialogBase
    {
        public AppRule Rule;
        readonly TextBox name, fileName, product, company, original, publisher, hash;
        readonly CheckBox useFile, useProduct, useSign, useHash, whole;
        readonly RadioButton rBlocked, rSchedule, rAllowed;
        readonly Label summary;
        readonly FlowLayoutPanel details;
        readonly Button toggle;
        const int W = 640;

        public RuleEditForm(AppRule rule, bool isNew) : base(isNew ? "Добавление программы" : "Изменение программы")
        {
            Rule = rule;
            var col = Theme.Column();
            Controls.Add(col);

            col.Controls.Add(Theme.Title(isNew ? "Новая программа" : "Программа: " + rule.Name));
            if (!Util.Empty(rule.ExamplePath)) col.Controls.Add(Theme.Hint("Файл: " + rule.ExamplePath, W));

            col.Controls.Add(new Label { Text = "Название (как вам удобно):", AutoSize = true, Margin = new Padding(0, Theme.S(6), 0, Theme.S(2)) });
            name = new TextBox { Text = rule.Name, Width = Theme.S(W), Font = Theme.F(12) };
            col.Controls.Add(name);

            col.Controls.Add(Theme.H2("Что разрешено?"));
            rBlocked = Radio(col, "⛔  Запрещено всегда", "Программа будет закрываться сразу после запуска.");
            rSchedule = Radio(col, "🕒  Только в игровое время", "Можно запускать только в часы, указанные в разделе «Расписание».");
            rAllowed = Radio(col, "✅  Разрешено всегда", "Никогда не закрывается и не считается игрой (например, учебные программы).");
            rBlocked.Checked = rule.Mode == AppMode.Blocked;
            rSchedule.Checked = rule.Mode == AppMode.Schedule;
            rAllowed.Checked = rule.Mode == AppMode.Allowed;

            col.Controls.Add(Theme.H2("Как узнавать программу?"));
            summary = Theme.Para("", W, Theme.Muted, 10.5f);
            col.Controls.Add(summary);
            toggle = Theme.Secondary("Показать подробности ▾");
            col.Controls.Add(toggle);

            details = Theme.Column();
            details.Visible = false;
            col.Controls.Add(details);
            details.Controls.Add(Theme.Hint("Для запрета достаточно совпадения любого отмеченного признака — переименование или копирование файла не поможет. " +
                                            "Для разрешения должны совпасть все отмеченные признаки.", W));

            useFile = Check(details, "По имени файла", rule.UseFileName);
            fileName = Field(details, rule.FileName, false, "Можно указать несколько имён через точку с запятой.");

            useProduct = Check(details, "По внутреннему названию программы (работает, даже если файл переименовали)", rule.UseProduct);
            product = Labeled(details, "Название продукта:", rule.ProductName);
            company = Labeled(details, "Компания:", rule.CompanyName);
            original = Labeled(details, "Исходное имя файла:", rule.OriginalFileName);

            useSign = Check(details, "По цифровой подписи издателя", rule.UseSignature);
            publisher = Field(details, rule.Publisher, false, Util.Empty(rule.Publisher) && isNew ? "У этого файла нет цифровой подписи." : null);
            whole = new CheckBox { Text = "Применять ко всем программам этого издателя", AutoSize = true, Checked = rule.WholePublisher, Margin = new Padding(Theme.S(24), 0, 0, Theme.S(8)) };
            details.Controls.Add(whole);

            useHash = Check(details, "По отпечатку файла (точная копия этого файла, SHA-256)", rule.UseHash);
            hash = Field(details, rule.Sha256, true, null);

            toggle.Click += delegate
            {
                details.Visible = !details.Visible;
                toggle.Text = details.Visible ? "Скрыть подробности ▴" : "Показать подробности ▾";
            };
            foreach (CheckBox cb in new[] { useFile, useProduct, useSign, useHash }) cb.CheckedChanged += delegate { UpdateSummary(); };
            foreach (TextBox tb in new[] { fileName, product, original, publisher }) tb.TextChanged += delegate { UpdateSummary(); };
            UpdateSummary();

            var row = Theme.Row();
            row.Margin = new Padding(0, Theme.S(16), 0, 0);
            Button ok = Theme.Primary("💾  Сохранить");
            Button cancel = Theme.Secondary("Отмена");
            ok.Click += delegate { Save(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            row.Controls.Add(ok);
            row.Controls.Add(cancel);
            col.Controls.Add(row);
            CancelButton = cancel;
        }

        RadioButton Radio(FlowLayoutPanel col, string title, string desc)
        {
            var r = new RadioButton { Text = title + "\n" + desc, AutoSize = true, Font = Theme.F(11), Margin = new Padding(0, 0, 0, Theme.S(8)) };
            col.Controls.Add(r);
            return r;
        }

        CheckBox Check(FlowLayoutPanel col, string text, bool value)
        {
            var c = new CheckBox { Text = text, AutoSize = true, Checked = value, Font = Theme.F(11, FontStyle.Bold), Margin = new Padding(0, Theme.S(10), 0, Theme.S(2)) };
            col.Controls.Add(c);
            return c;
        }

        TextBox Field(FlowLayoutPanel col, string value, bool ro, string hint)
        {
            var t = new TextBox { Text = value ?? "", Width = Theme.S(W - 24), ReadOnly = ro, Margin = new Padding(Theme.S(24), 0, 0, Theme.S(4)) };
            col.Controls.Add(t);
            if (hint != null)
            {
                Label h = Theme.Hint(hint, W - 24);
                h.Margin = new Padding(Theme.S(24), 0, 0, Theme.S(4));
                col.Controls.Add(h);
            }
            return t;
        }

        TextBox Labeled(FlowLayoutPanel col, string label, string value)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(Theme.S(24), 0, 0, Theme.S(2)) };
            row.Controls.Add(new Label { Text = label, Width = Theme.S(170), Margin = new Padding(0, Theme.S(5), 0, 0) });
            var t = new TextBox { Text = value ?? "", Width = Theme.S(W - 24 - 175) };
            row.Controls.Add(t);
            col.Controls.Add(row);
            return t;
        }

        void UpdateSummary()
        {
            var p = new List<string>();
            if (useFile.Checked && !Util.Empty(fileName.Text)) p.Add("имени файла");
            if (useProduct.Checked && (!Util.Empty(product.Text) || !Util.Empty(original.Text))) p.Add("внутреннему названию");
            if (useSign.Checked && !Util.Empty(publisher.Text)) p.Add("цифровой подписи («" + publisher.Text + "»)");
            if (useHash.Checked && !Util.Empty(hash.Text)) p.Add("отпечатку файла");
            summary.Text = p.Count == 0 ? "⚠ Не выбран ни один признак — программа не будет распознаваться."
                                        : "Программа будет узнаваться по: " + string.Join(", ", p) + ". Обычно ничего менять не нужно.";
            summary.ForeColor = p.Count == 0 ? Theme.Red : Theme.Muted;
        }

        void Save()
        {
            if (Util.Empty(name.Text)) { Theme.Error(this, "Введите название."); name.Focus(); return; }
            var r = Rule.Clone();
            r.Name = name.Text.Trim();
            r.Mode = rBlocked.Checked ? AppMode.Blocked : rSchedule.Checked ? AppMode.Schedule : AppMode.Allowed;
            r.UseFileName = useFile.Checked; r.FileName = Util.Trim(fileName.Text);
            r.UseProduct = useProduct.Checked; r.ProductName = Util.Trim(product.Text); r.CompanyName = Util.Trim(company.Text); r.OriginalFileName = Util.Trim(original.Text);
            r.UseSignature = useSign.Checked; r.Publisher = Util.Trim(publisher.Text); r.WholePublisher = whole.Checked;
            r.UseHash = useHash.Checked; r.Sha256 = Util.Trim(hash.Text);
            bool any = (r.UseFileName && !Util.Empty(r.FileName)) || (r.UseProduct && (!Util.Empty(r.ProductName) || !Util.Empty(r.OriginalFileName))) ||
                       (r.UseSignature && !Util.Empty(r.Publisher)) || (r.UseHash && !Util.Empty(r.Sha256));
            if (!any) { Theme.Error(this, "Отметьте хотя бы один способ узнавать программу (нажмите «Показать подробности»)."); return; }
            if (r.UseSignature && r.WholePublisher && r.Publisher.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Theme.Error(this, "Нельзя применять правило ко всем программам Microsoft — это затронет Windows. Снимите галочку «ко всем программам этого издателя».");
                return;
            }
            if (r.Added == DateTime.MinValue) r.Added = DateTime.Now;
            Rule = r;
            DialogResult = DialogResult.OK;
        }
    }

    // ================================================================= игровое время / запрет по расписанию
    public class ScheduleEditForm : DialogBase
    {
        public TimeSlot Slot;
        readonly RadioButton rAllow, rBlock;
        readonly ComboBox target;
        readonly CheckBox[] days = new CheckBox[7];
        readonly DateTimePicker from, to;
        readonly Label summary;

        public ScheduleEditForm(TimeSlot slot) : base(L.T("Schedule Rule", "Правило расписания", "Правило розкладу"))
        {
            Slot = slot;
            var col = Theme.Column();
            Controls.Add(col);
            col.Controls.Add(Theme.Title(slot.IsBlock ? L.T("Block by Schedule", "Запретить по расписанию", "Заборонити за розкладом") : L.T("Allow Play Time", "Когда можно играть?", "Коли можна грати?")));

            col.Controls.Add(Theme.H2(L.T("1. Action during this window", "1. Что делать в это время?", "1. Що робити в цей час?")));
            var modeRow = Theme.Row();
            modeRow.Dock = DockStyle.None;
            rAllow = new RadioButton { Text = L.T("✅ Allow playing", "✅ Разрешить играть", "✅ Дозволити грати"), AutoSize = true, Checked = !slot.IsBlock, Font = Theme.F(11, FontStyle.Bold), Margin = new Padding(0, 0, Theme.S(18), 0) };
            rBlock = new RadioButton { Text = L.T("⛔ Block (study / sleep)", "⛔ Запретить (учёба / сон)", "⛔ Заборонити (навчання / сон)"), AutoSize = true, Checked = slot.IsBlock, Font = Theme.F(11, FontStyle.Bold) };
            rAllow.CheckedChanged += delegate { Refresh2(); };
            rBlock.CheckedChanged += delegate { Refresh2(); };
            modeRow.Controls.Add(rAllow);
            modeRow.Controls.Add(rBlock);
            col.Controls.Add(modeRow);

            var tgtRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.S(6), 0, Theme.S(4)) };
            tgtRow.Controls.Add(new Label { Text = L.T("Applies to:", "К чему относится:", "Стосується:"), AutoSize = true, Margin = new Padding(0, Theme.S(5), Theme.S(8), 0) });
            target = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(280), Font = Theme.Base };
            target.Items.AddRange(L.En ? new object[] { "Games & Gaming Sites", "Games only", "Gaming Sites only" }
                : L.Uk ? new object[] { "Ігри та ігрові сайти", "Лише ігри (програми)", "Лише ігрові сайти" }
                : new object[] { "Игры и игровые сайты", "Только игры (программы)", "Только игровые сайты" });
            target.SelectedIndex = Math.Max(0, Math.Min(2, (int)slot.Target));
            target.SelectedIndexChanged += delegate { Refresh2(); };
            tgtRow.Controls.Add(target);
            col.Controls.Add(tgtRow);

            col.Controls.Add(Theme.H2(L.T("2. Select days of week", "2. Выберите дни недели", "2. Оберіть дні тижня")));
            col.Controls.Add(Theme.Hint(L.T("Click days to toggle — selected days turn blue.", "Нажмите на нужные дни — выбранные станут синими.", "Натисніть на потрібні дні — обрані стануть синіми."), 600));
            var dayRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, Theme.S(6)) };
            for (int i = 0; i < 7; i++)
            {
                var cb = new CheckBox
                {
                    Text = ScheduleLogic.DayShort[i],
                    Appearance = Appearance.Button,
                    FlatStyle = FlatStyle.Flat,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Size = new Size(Theme.S(72), Theme.S(52)),
                    Font = Theme.F(13, FontStyle.Bold),
                    Checked = (slot.DaysMask & (1 << i)) != 0,
                    Margin = new Padding(0, 0, Theme.S(8), 0),
                    Cursor = Cursors.Hand
                };
                cb.FlatAppearance.BorderColor = Color.FromArgb(200, 205, 215);
                cb.FlatAppearance.CheckedBackColor = Theme.Accent;
                cb.FlatAppearance.MouseOverBackColor = Color.FromArgb(220, 232, 248);
                cb.CheckedChanged += delegate { Refresh2(); };
                days[i] = cb;
                dayRow.Controls.Add(cb);
            }
            col.Controls.Add(dayRow);
            var quick = Theme.Row();
            quick.Dock = DockStyle.None;
            quick.Controls.Add(QuickBtn(L.T("Weekdays", "Будни", "Будні"), 0x1F));
            quick.Controls.Add(QuickBtn(L.T("Weekends", "Выходные", "Вихідні"), 0x60));
            quick.Controls.Add(QuickBtn(L.T("All days", "Все дни", "Усі дні"), 0x7F));
            quick.Controls.Add(QuickBtn(L.T("Clear", "Снять все", "Зняти все"), 0));
            col.Controls.Add(quick);

            col.Controls.Add(Theme.H2(L.T("3. Select time", "3. Укажите время", "3. Вкажіть час")));
            var timeRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            from = Picker(slot.FromMin);
            to = Picker(slot.ToMin);
            timeRow.Controls.Add(new Label { Text = L.T("from", "с", "з"), Font = Theme.F(14), AutoSize = true, Margin = new Padding(0, Theme.S(6), Theme.S(8), 0) });
            timeRow.Controls.Add(from);
            timeRow.Controls.Add(new Label { Text = L.T("to", "до", "до"), Font = Theme.F(14), AutoSize = true, Margin = new Padding(Theme.S(16), Theme.S(6), Theme.S(8), 0) });
            timeRow.Controls.Add(to);
            col.Controls.Add(timeRow);
            col.Controls.Add(Theme.Hint(L.T("Use ▲▼ arrows or type hours/minutes. If 'to' is earlier than 'from', it spans midnight. Equal times mean 'all day'.",
                "Меняйте часы и минуты стрелками ▲▼ или вводите с клавиатуры. Если «до» раньше, чем «с», время продолжится после полуночи. Одинаковое время «с» и «до» означает «весь день».",
                "Змінюйте години та хвилини стрілками ▲▼ або з клавіатури. Якщо «до» раніше за «з», час продовжиться після півночі. Однаковий час означає «весь день»."), 600));

            summary = new Label { AutoSize = true, MaximumSize = new Size(Theme.S(600), 0), Font = Theme.F(12, FontStyle.Bold), ForeColor = Theme.Green, Margin = new Padding(0, Theme.S(12), 0, 0) };
            col.Controls.Add(summary);
            from.ValueChanged += delegate { Refresh2(); };
            to.ValueChanged += delegate { Refresh2(); };

            var row = Theme.Row();
            row.Dock = DockStyle.None;
            row.Margin = new Padding(0, Theme.S(16), 0, 0);
            Button ok = Theme.Primary(L.T("💾  Save", "💾  Сохранить", "💾  Зберегти"));
            Button cancel = Theme.Secondary(L.T("Cancel", "Отмена", "Скасувати"));
            ok.Click += delegate { Save(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            row.Controls.Add(ok);
            row.Controls.Add(cancel);
            col.Controls.Add(row);
            CancelButton = cancel;
            Refresh2();
        }

        Button QuickBtn(string text, int mask)
        {
            Button b = Theme.Secondary(text);
            b.Font = Theme.F(10);
            b.Click += delegate { for (int i = 0; i < 7; i++) days[i].Checked = (mask & (1 << i)) != 0; };
            return b;
        }

        static DateTimePicker Picker(int min)
        {
            return new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "HH:mm",
                ShowUpDown = true,
                Font = Theme.F(16),
                Width = Theme.S(110),
                Value = DateTime.Today.AddMinutes(min % (24 * 60))
            };
        }

        TimeSlot Current()
        {
            int mask = 0;
            for (int i = 0; i < 7; i++) if (days[i].Checked) mask |= 1 << i;
            return new TimeSlot
            {
                DaysMask = mask,
                FromMin = from.Value.Hour * 60 + from.Value.Minute,
                ToMin = to.Value.Hour * 60 + to.Value.Minute,
                IsBlock = rBlock.Checked,
                Target = (ScheduleTarget)Math.Max(0, target.SelectedIndex)
            };
        }

        void Refresh2()
        {
            foreach (CheckBox cb in days)
            {
                cb.BackColor = cb.Checked ? Theme.Accent : Color.White;
                cb.ForeColor = cb.Checked ? Color.White : Theme.Text;
            }
            TimeSlot s = Current();
            if (s.DaysMask == 0) { summary.Text = "⚠ Выберите хотя бы один день."; summary.ForeColor = Theme.Red; return; }
            int d = ScheduleLogic.Duration(s);
            summary.ForeColor = s.IsBlock ? Theme.Red : Theme.Green;
            summary.Text = (s.IsBlock ? "⛔ Запретить (" : "✅ Разрешить (") + ScheduleLogic.TargetText(s.Target) + "): " +
                           ScheduleLogic.DaysText(s.DaysMask) + ", " + ScheduleLogic.TimeRange(s) +
                           "  (" + ((d / 60 > 0 ? d / 60 + " ч " : "") + (d % 60 > 0 ? d % 60 + " мин" : "")).Trim() + ")";
        }

        void Save()
        {
            TimeSlot s = Current();
            if (s.DaysMask == 0) { Theme.Error(this, "Выберите хотя бы один день недели."); return; }
            Slot = s;
            DialogResult = DialogResult.OK;
        }
    }

    // ================================================================= выбор из запущенных программ
    public class ProcessPickForm : DialogBase
    {
        public string SelectedPath;
        readonly ListView lv;

        public ProcessPickForm() : base("Выбор из запущенных программ")
        {
            AutoSize = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            ClientSize = new Size(Theme.S(900), Theme.S(600));
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            layout.Controls.Add(Theme.Hint("Запустите игру, сверните её (клавиши Alt+Tab), нажмите «Обновить список» и выберите игру. " +
                                           "Сверху показаны программы с открытыми окнами.", 840), 0, 0);
            lv = Theme.List(new[] { "Программа", "Окно", "Файл" }, new[] { 260, 260, 340 });
            lv.DoubleClick += delegate { Pick(); };
            layout.Controls.Add(lv, 0, 1);
            var row = Theme.Row();
            Button ok = Theme.Primary("Выбрать");
            Button refresh = Theme.Secondary("🔄  Обновить список");
            Button cancel = Theme.Secondary("Отмена");
            ok.Click += delegate { Pick(); };
            refresh.Click += delegate { Fill(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            row.Controls.AddRange(new Control[] { ok, refresh, cancel });
            layout.Controls.Add(row, 0, 2);
            CancelButton = cancel;
            Fill();
        }

        void Fill()
        {
            Cursor.Current = Cursors.WaitCursor;
            var seen = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            var titled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.SessionId == 0) continue;
                    string path = GuardEngine.GetProcessPath(p.Id);
                    if (path == null || Util.IsProtectedPath(path)) continue;
                    string title = "";
                    try { title = p.MainWindowTitle; } catch { }
                    if (title.Length > 0) titled.Add(path);
                    string[] old;
                    if (seen.TryGetValue(path, out old)) { if (old[1].Length == 0 && title.Length > 0) old[1] = title; continue; }
                    FileFacts f = FileInspector.Get(path);
                    seen[path] = new[] { f != null ? f.BestName : System.IO.Path.GetFileName(path), title, path };
                }
                catch { }
                finally { p.Dispose(); }
            }
            lv.BeginUpdate();
            lv.Items.Clear();
            foreach (var kv in seen.OrderBy(k => titled.Contains(k.Key) ? 0 : 1).ThenBy(k => k.Value[0]))
            {
                var it = new ListViewItem(kv.Value) { Tag = kv.Key };
                if (!titled.Contains(kv.Key)) it.ForeColor = Theme.Muted;
                lv.Items.Add(it);
            }
            lv.EndUpdate();
            Theme.StretchLast(lv);
            Cursor.Current = Cursors.Default;
        }

        void Pick()
        {
            if (lv.SelectedItems.Count == 0) { Theme.Info(this, "Выберите программу в списке."); return; }
            SelectedPath = lv.SelectedItems[0].Tag as string;
            DialogResult = DialogResult.OK;
        }
    }

    // ================================================================= выбор из готового списка
    public class PickItem
    {
        public string Text;
        public object Tag;
        public bool Exists;
        public override string ToString() { return Text + (Exists ? "   (уже в списке)" : ""); }
    }

    public class CatalogPickForm : DialogBase
    {
        public List<object> Selected = new List<object>();
        public int ModeIndex;
        readonly CheckedListBox list;
        readonly ComboBox mode;

        public CatalogPickForm(string title, string hint, List<PickItem> items, string[] modes) : base(title)
        {
            var col = Theme.Column();
            Controls.Add(col);
            col.Controls.Add(Theme.Title(title));
            col.Controls.Add(Theme.Hint(hint, 560));
            list = new CheckedListBox { Width = Theme.S(560), Height = Theme.S(360), CheckOnClick = true, Font = Theme.F(12), BorderStyle = BorderStyle.FixedSingle };
            foreach (PickItem it in items) list.Items.Add(it, !it.Exists);
            col.Controls.Add(list);
            var sel = Theme.Row();
            sel.Dock = DockStyle.None;
            Button all = Theme.Secondary("Отметить все");
            Button none = Theme.Secondary("Снять все");
            all.Font = none.Font = Theme.F(10);
            all.Click += delegate { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, true); };
            none.Click += delegate { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, false); };
            sel.Controls.Add(all);
            sel.Controls.Add(none);
            col.Controls.Add(sel);
            col.Controls.Add(new Label { Text = "Что разрешить для отмеченных:", AutoSize = true });
            mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(360), Margin = new Padding(0, 0, 0, Theme.S(10)) };
            mode.Items.AddRange(modes);
            mode.SelectedIndex = 0;
            col.Controls.Add(mode);
            var row = Theme.Row();
            row.Dock = DockStyle.None;
            Button ok = Theme.Primary("➕  Добавить отмеченные");
            Button cancel = Theme.Secondary("Отмена");
            ok.Click += delegate
            {
                foreach (PickItem it in list.CheckedItems) if (!it.Exists) Selected.Add(it.Tag);
                ModeIndex = mode.SelectedIndex;
                DialogResult = DialogResult.OK;
            };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            row.Controls.Add(ok);
            row.Controls.Add(cancel);
            col.Controls.Add(row);
            CancelButton = cancel;
        }
    }

    // ================================================================= пароли
    public class ChangePasswordForm : DialogBase
    {
        readonly TextBox old, p1, p2;
        readonly bool fresh;

        public ChangePasswordForm(bool fresh) : base(fresh ? "Новый пароль родителя" : "Смена пароля")
        {
            this.fresh = fresh;
            if (fresh) StartPosition = FormStartPosition.CenterScreen;
            var col = Theme.Column();
            Controls.Add(col);
            col.Controls.Add(Theme.Title(fresh ? "Задайте пароль родителя" : "Смена пароля"));
            if (!fresh) old = Box(col, "Текущий пароль:");
            p1 = Box(col, "Новый пароль (не короче 4 символов):");
            p2 = Box(col, "Повторите новый пароль:");
            var row = Theme.Row();
            row.Dock = DockStyle.None;
            Button ok = Theme.Primary("💾  Сохранить");
            Button cancel = Theme.Secondary("Отмена");
            ok.Click += delegate { Save(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            row.Controls.Add(ok);
            row.Controls.Add(cancel);
            col.Controls.Add(row);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        static TextBox Box(FlowLayoutPanel col, string label)
        {
            col.Controls.Add(new Label { Text = label, AutoSize = true });
            var t = new TextBox { UseSystemPasswordChar = true, Width = Theme.S(380), Font = Theme.F(13), Margin = new Padding(0, 0, 0, Theme.S(10)) };
            col.Controls.Add(t);
            return t;
        }

        void Save()
        {
            if (!fresh && !Password.Check(ConfigStore.Read(), old.Text)) { Theme.Error(this, "Текущий пароль введён неверно."); return; }
            if (p1.Text.Length < 4) { Theme.Error(this, "Пароль должен быть не короче 4 символов."); return; }
            if (p1.Text != p2.Text) { Theme.Error(this, "Пароли не совпадают."); return; }
            string pwd = p1.Text;
            ConfigStore.Update(c => Password.Set(c, pwd));
            Journal.Write(Environment.UserName, "Пароль родителя изменён");
            Theme.Info(this, "Пароль сохранён.");
            DialogResult = DialogResult.OK;
        }
    }

    public class PasswordPromptForm : DialogBase
    {
        readonly TextBox box;
        public string Value { get { return box.Text; } }

        public PasswordPromptForm(string title, string text) : base(title)
        {
            var col = Theme.Column();
            Controls.Add(col);
            col.Controls.Add(Theme.Title(title));
            col.Controls.Add(Theme.Para(text, 420));
            box = new TextBox { UseSystemPasswordChar = true, Width = Theme.S(420), Font = Theme.F(13), Margin = new Padding(0, 0, 0, Theme.S(10)) };
            col.Controls.Add(box);
            var row = Theme.Row();
            row.Dock = DockStyle.None;
            Button ok = Theme.Danger("Продолжить");
            Button cancel = Theme.Secondary("Отмена");
            ok.Click += delegate { DialogResult = DialogResult.OK; };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            row.Controls.Add(ok);
            row.Controls.Add(cancel);
            col.Controls.Add(row);
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }

    // ================================================================= О программе
    public class AboutForm : DialogBase
    {
        public AboutForm(bool isAdmin = false) : base(L.T("About KidGuard", "О программе KidGuard", "Про програму KidGuard"))
        {
            var col = Theme.Column();
            Controls.Add(col);

            var top = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, Theme.S(10)) };
            top.Controls.Add(new PictureBox
            {
                Image = Theme.AppIcon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(Theme.S(56), Theme.S(56)), Margin = new Padding(0, 0, Theme.S(14), 0)
            });
            var hdr = Theme.Column();
            hdr.Controls.Add(Theme.Title(isAdmin ? "KidGuard Super-Admin" : "KidGuard"));
            hdr.Controls.Add(Theme.Hint(L.T("Version ", "Версия ", "Версія ") + Paths.Version + "  ·  " + Paths.Year, 380));
            top.Controls.Add(hdr);
            col.Controls.Add(top);

            col.Controls.Add(Theme.Para(L.T(
                "Parental control for games and gaming websites with tamper protection, signature & WASD detection, schedule, and encrypted remote management.",
                "Родительский контроль игр и игровых сайтов с защитой от обхода (подписи, WASD), расписанием и зашифрованным удалённым управлением.",
                "Батьківський контроль ігор та ігрових сайтів із захистом від обходу (підписи, WASD), розкладом і зашифрованим віддаленим керуванням."), 460));

            col.Controls.Add(Theme.Para(L.T("Author: ", "Автор: ", "Автор: ") + Paths.Author + "\n" +
                                        L.T("Year: ", "Год: ", "Рік: ") + Paths.Year + "\n" +
                                        L.T("License: ", "Лицензия: ", "Ліцензія: ") + Paths.LicenseName, 460, Theme.Text, 11f));

            var link = new LinkLabel
            {
                Text = Paths.RepoUrl,
                Font = Theme.F(11, FontStyle.Underline),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, Theme.S(10))
            };
            link.LinkClicked += delegate
            {
                try { Process.Start(new ProcessStartInfo(Paths.RepoUrl) { UseShellExecute = true }); } catch { }
            };
            col.Controls.Add(link);

            col.Controls.Add(Theme.Hint(L.T(
                "Open-source licenses:\n• KidGuard — MIT License (© 2026 Santolege)\n• Built on Microsoft .NET Framework 4.x (Windows built-in)",
                "Лицензии:\n• KidGuard — лицензия MIT (© 2026 Santolege)\n• Собрано на базе Microsoft .NET Framework 4.x (встроен в Windows)",
                "Ліцензії:\n• KidGuard — ліцензія MIT (© 2026 Santolege)\n• Зібрано на базі Microsoft .NET Framework 4.x (вбудовано в Windows)"), 460));

            Button ok = Theme.Primary("OK");
            ok.Click += delegate { DialogResult = DialogResult.OK; };
            col.Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = ok;
        }
    }
}
