using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace KidGuard
{
    // ================================================================= Удалённый доступ (QR, Wi-Fi и Интернет)
    public class RemotePage : UserControl
    {
        readonly CheckBox enabled;
        readonly TextBox devName, relayUrl;
        readonly NumericUpDown lanPort;
        readonly PictureBox qrBox;
        readonly Label qrInfo;
        readonly TextBox qrCodeText;
        readonly ListView clientsLv;
        Bitmap lastQr;
        string lastPayload;
        bool loading = true;

        public RemotePage()
        {
            BackColor = Theme.Bg;
            const int W = 860;
            Config cfg = ConfigStore.Read();

            var col = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            Controls.Add(col);
            col.Controls.Add(Theme.Title(L.T("Remote Access (Phone & Super-Admin)", "Удалённый доступ (телефон и суперадминистратор)", "Віддалений доступ (телефон і суперадміністратор)")));
            col.Controls.Add(Theme.Hint(L.T("Change any setting remotely from a parent's Android phone or a Windows Super-Admin PC. One-time pairing via QR code. Syncs over local Wi-Fi or the Internet (AES-256 E2EE).",
                "Вы можете менять любые настройки этой программы с телефона родителя (Android) или с компьютера суперадминистратора (Windows). Подключение происходит один раз по одноразовому QR-коду. Синхронизация работает как по домашнему Wi-Fi, так и через интернет.",
                "Ви можете змінювати будь-які налаштування цієї програми з телефону батьків (Android) або з комп’ютера суперадміністратора (Windows). Підключення відбувається один раз за одноразовим QR-кодом. Синхронізація працює через домашній Wi-Fi та Інтернет."), W));

            bool listening = Paths.Demo || RemoteServerHost.IsLocalServerResponding(cfg.LanPort);
            col.Controls.Add(Theme.Card(listening ? Theme.GreenBg : Theme.RedBg, W,
                new Label
                {
                    Text = listening
                        ? L.T("✅  Remote server is listening (port " + cfg.LanPort + ", Wi-Fi: http://" + LanHelper.GetPrimaryLanIp() + ":" + cfg.LanPort + ")",
                              "✅  Сервер удалённого доступа работает (порт " + cfg.LanPort + ", Wi-Fi: http://" + LanHelper.GetPrimaryLanIp() + ":" + cfg.LanPort + ")",
                              "✅  Сервер віддаленого доступу працює (порт " + cfg.LanPort + ", Wi-Fi: http://" + LanHelper.GetPrimaryLanIp() + ":" + cfg.LanPort + ")")
                        : L.T("⚠  Remote server is NOT responding on port " + cfg.LanPort + " — check Settings or restart KidGuard",
                              "⚠  Сервер удалённого доступа не отвечает на порту " + cfg.LanPort + " — проверьте, что удалённый доступ включён",
                              "⚠  Сервер віддаленого доступу не відповідає на порту " + cfg.LanPort),
                    Font = Theme.F(11.5f, FontStyle.Bold),
                    ForeColor = listening ? Theme.Green : Theme.Red,
                    AutoSize = true
                }));

            // ---- Карточка 1: Генерация одноразового QR-кода
            col.Controls.Add(Theme.H2(L.T("1. Pair a new device (one-time QR code)", "1. Подключить новое устройство (одноразовый QR-код)", "1. Підключити новий пристрій (одноразовий QR-код)")));
            var btnRow = Theme.Row();
            btnRow.Dock = DockStyle.None;
            Button bParent = Theme.Primary(L.T("📱  QR Code for Parent Phone (Android)", "📱  QR-код для телефона родителя (Android)", "📱  QR-код для телефону батьків (Android)"));
            Button bSuper = Theme.Success(L.T("🛡  QR Code for Super-Admin (Windows)", "🛡  QR-код для суперадминистратора (Windows)", "🛡  QR-код для суперадміністратора (Windows)"));
            bParent.Click += delegate { GenerateQr("parent"); };
            bSuper.Click += delegate { GenerateQr("superadmin"); };
            btnRow.Controls.Add(bParent);
            btnRow.Controls.Add(bSuper);
            col.Controls.Add(btnRow);

            var qrPanel = new FlowLayoutPanel
            {
                BackColor = Color.White,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                Padding = new Padding(Theme.S(18)),
                Margin = new Padding(0, Theme.S(6), 0, Theme.S(12)),
                MinimumSize = new Size(Theme.S(W), Theme.S(260))
            };
            qrBox = new PictureBox
            {
                Size = new Size(Theme.S(230), Theme.S(230)),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.FromArgb(248, 249, 252),
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, Theme.S(20), 0)
            };
            var qrRight = Theme.Column();
            qrInfo = Theme.Para(L.T("Click a button above to generate a one-time QR code.\n\n" +
                                "• Valid for 15 minutes and works only once — burned immediately after scanning.\n" +
                                "• Scan it in the KidGuard Android app or paste the code in KidGuardAdmin on Windows.",
                                "Нажмите одну из кнопок выше, чтобы создать одноразовый QR-код.\n\n" +
                                "• Код действует 15 минут и работает только один раз — после сканирования он сразу сгорает.\n" +
                                "• Отсканируйте QR-код в приложении KidGuard на Android или в программе KidGuardAdmin на Windows.",
                                "Натисніть одну з кнопок вище, щоб створити одноразовий QR-код.\n\n" +
                                "• Код діє 15 хвилин і працює лише один раз — після сканування одразу згорає.\n" +
                                "• Відскануйте QR-код у додатку KidGuard на Android або вставте код у KidGuardAdmin на Windows."), 560, Theme.Muted, 10.5f);
            qrRight.Controls.Add(qrInfo);
            qrCodeText = new TextBox
            {
                ReadOnly = true,
                Width = Theme.S(550),
                Font = Theme.F(9.5f),
                Margin = new Padding(0, Theme.S(4), 0, Theme.S(8)),
                Visible = false
            };
            qrRight.Controls.Add(qrCodeText);
            var qrActions = Theme.Row();
            qrActions.Dock = DockStyle.None;
            Button bCopy = Theme.Secondary(L.T("📋  Copy pairing code", "📋  Скопировать код", "📋  Скопіювати код"));
            Button bSave = Theme.Secondary(L.T("💾  Save QR as PNG", "💾  Сохранить QR как PNG", "💾  Зберегти QR як PNG"));
            bCopy.Click += delegate
            {
                if (Util.Empty(lastPayload)) { Theme.Info(this, "Сначала создайте QR-код."); return; }
                Clipboard.SetText(lastPayload);
                Theme.Info(this, "Одноразовый код подключения скопирован в буфер обмена.");
            };
            bSave.Click += delegate
            {
                if (lastQr == null) { Theme.Info(this, "Сначала создайте QR-код."); return; }
                using (var sfd = new SaveFileDialog { Filter = "Изображение PNG|*.png", FileName = "KidGuard-QR.png" })
                    if (sfd.ShowDialog(this) == DialogResult.OK) lastQr.Save(sfd.FileName, ImageFormat.Png);
            };
            qrActions.Controls.Add(bCopy);
            qrActions.Controls.Add(bSave);
            qrRight.Controls.Add(qrActions);
            qrPanel.Controls.Add(qrBox);
            qrPanel.Controls.Add(qrRight);
            col.Controls.Add(qrPanel);

            // ---- Карточка 2: Подключённые устройства
            col.Controls.Add(Theme.H2(L.T("2. Paired devices", "2. Подключённые устройства", "2. Підключені пристрої")));
            clientsLv = Theme.List(L.En ? new[] { "Device", "Role", "Paired", "Last sync" } : L.Uk ? new[] { "Пристрій", "Права", "Підключено", "Остання синхронізація" } : new[] { "Устройство", "Права", "Подключено", "Последняя синхронизация" }, new[] { 260, 180, 190, 210 });
            clientsLv.Dock = DockStyle.None;
            clientsLv.Size = new Size(Theme.S(W), Theme.S(165));
            col.Controls.Add(clientsLv);
            var cRow = Theme.Row();
            cRow.Dock = DockStyle.None;
            Button bRefresh = Theme.Secondary(L.T("🔄  Refresh", "🔄  Обновить список", "🔄  Оновити список"));
            Button bRevoke = Theme.Danger(L.T("🚫  Revoke access", "🚫  Отключить выбранное устройство", "🚫  Відключити вибраний пристрій"));
            bRefresh.Click += delegate { ReloadClients(); };
            bRevoke.Click += delegate { RevokeSelected(); };
            cRow.Controls.Add(bRefresh);
            cRow.Controls.Add(bRevoke);
            col.Controls.Add(cRow);

            // ---- Карточка 3: Настройки сети (Wi-Fi и Интернет)
            col.Controls.Add(Theme.H2(L.T("3. Network Settings (Local Wi-Fi & Internet)", "3. Настройки связи (домашний Wi-Fi и Интернет)", "3. Налаштування зв’язку (домашній Wi-Fi та Інтернет)")));
            enabled = new CheckBox { Text = L.T("Allow remote control of this PC", "Разрешить удалённое управление этим компьютером", "Дозволити віддалене керування цим комп’ютером"), Checked = cfg.RemoteEnabled, AutoSize = true, Margin = new Padding(0, 0, 0, Theme.S(8)) };
            col.Controls.Add(enabled);

            col.Controls.Add(new Label { Text = L.T("PC name (shown on phone & Super-Admin):", "Название этого компьютера (будет видно на телефоне и у суперадминистратора):", "Назва цього комп’ютера (видна на телефоні та у суперадміністратора):"), AutoSize = true });
            devName = new TextBox { Text = cfg.DeviceName, Width = Theme.S(420), Font = Theme.Base, Margin = new Padding(0, Theme.S(2), 0, Theme.S(8)) };
            col.Controls.Add(devName);

            string lanIp = LanHelper.GetPrimaryLanIp();
            col.Controls.Add(Theme.Para(L.T("Local Wi-Fi address: http://" + lanIp + ":" + cfg.LanPort + "  (can be opened in Android Chrome at home)",
                "Адрес в домашней сети Wi-Fi: http://" + lanIp + ":" + cfg.LanPort + "  (можно открыть прямо в браузере телефона на Android, если вы дома)",
                "Адреса в домашній мережі Wi-Fi: http://" + lanIp + ":" + cfg.LanPort + "  (можна відкрити прямо в браузері телефону вдома)"), W, Theme.Accent, 10.5f));

            var portRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, Theme.S(8)) };
            portRow.Controls.Add(new Label { Text = L.T("Wi-Fi port:", "Порт для Wi-Fi:", "Порт для Wi-Fi:"), AutoSize = true, Margin = new Padding(0, Theme.S(5), Theme.S(8), 0) });
            lanPort = new NumericUpDown { Minimum = 1024, Maximum = 65535, Value = cfg.LanPort, Width = Theme.S(100), Font = Theme.Base };
            portRow.Controls.Add(lanPort);
            col.Controls.Add(portRow);

            col.Controls.Add(new Label { Text = L.T("Internet Relay URL (for remote sync outside home Wi-Fi):", "Адрес сервера синхронизации через Интернет (Relay URL, необязательно):", "Адреса сервера синхронізації через Інтернет (Relay URL, необов’язково):"), AutoSize = true });
            relayUrl = new TextBox { Text = cfg.RelayUrl, Width = Theme.S(600), Font = Theme.Base, Margin = new Padding(0, Theme.S(2), 0, Theme.S(4)) };
            col.Controls.Add(relayUrl);
            col.Controls.Add(Theme.Hint(L.T("Deploy relay/server.js (e.g., on Render/Railway) and paste its URL here for sync over mobile internet. All traffic is AES-256 E2EE.",
                "Если указать адрес сервера ретрансляции (из папки relay/server.js, запущенного в интернете), синхронизация будет работать даже вдали от дома. Все данные шифруются сквозным шифрованием AES-256 — сервер их не видит.",
                "Якщо вказати адресу сервера ретрансляції (relay/server.js), синхронізація працюватиме навіть поза домом. Усі дані шифруються наскрізним шифруванням AES-256."), W));

            Button bSaveNet = Theme.Primary(L.T("💾  Save network settings", "💾  Сохранить сетевые настройки", "💾  Зберегти мережеві налаштування"));
            bSaveNet.Click += delegate { SaveNetwork(); };
            col.Controls.Add(bSaveNet);

            ReloadClients();
            loading = false;
        }

        void GenerateQr(string role)
        {
            SaveNetworkSilent();
            if (!Paths.Demo && Gui.IsAdmin()) Installer.EnsureFirewallRule((int)lanPort.Value);
            string pairCode = E2ee.NewHexToken(20);
            string aesKey = E2ee.NewKeyBase64();
            Config cfg = ConfigStore.Update(c =>
            {
                c.PendingPairings.RemoveAll(p => p.ExpiresAt <= DateTime.Now);
                c.PendingPairings.Add(new PendingPairing
                {
                    PairCode = pairCode,
                    Role = role,
                    AesKey = aesKey,
                    CreatedAt = DateTime.Now,
                    ExpiresAt = DateTime.Now.AddMinutes(15)
                });
            });

            var payload = new QrPairingPayload
            {
                v = 1,
                id = cfg.DeviceId,
                name = cfg.DeviceName,
                lan = "http://" + LanHelper.GetPrimaryLanIp() + ":" + cfg.LanPort,
                relay = (cfg.RelayUrl ?? "").Trim(),
                code = pairCode,
                key = aesKey,
                role = role
            };
            lastPayload = payload.ToQrString();
            if (lastQr != null) lastQr.Dispose();
            lastQr = QrCode.Render(lastPayload, 6, 4);
            qrBox.Image = lastQr;
            qrCodeText.Text = lastPayload;
            qrCodeText.Visible = true;
            qrInfo.ForeColor = Theme.Text;
            qrInfo.Text = (role == "superadmin" ? "🛡 Одноразовый QR-код для СУПЕРАДМИНИСТРАТОРА" : "📱 Одноразовый QR-код для РОДИТЕЛЯ (Android)") +
                          "\nДействует 15 минут (до " + DateTime.Now.AddMinutes(15).ToString("HH:mm") + ") и сгорает сразу после первого подключения.\n" +
                          "Wi-Fi: " + payload.lan + (Util.Empty(payload.relay) ? "" : "\nИнтернет: " + payload.relay);
        }

        void ReloadClients()
        {
            Config cfg = ConfigStore.Read();
            clientsLv.BeginUpdate();
            clientsLv.Items.Clear();
            foreach (PairedClient p in cfg.PairedClients)
            {
                var it = new ListViewItem(new[]
                {
                    p.Name,
                    p.Role == "superadmin" ? "🛡 Суперадминистратор" : "📱 Родитель",
                    p.PairedAt.ToString("dd.MM.yyyy HH:mm"),
                    p.LastSync.ToString("dd.MM.yyyy HH:mm")
                });
                it.Tag = p.ClientId;
                clientsLv.Items.Add(it);
            }
            if (cfg.PairedClients.Count == 0)
                clientsLv.Items.Add(new ListViewItem(new[] { L.T("No paired devices yet", "Пока нет подключённых устройств", "Поки немає підключених пристроїв"), "", "", "" }) { ForeColor = Theme.Muted });
            clientsLv.EndUpdate();
            Theme.StretchLast(clientsLv);
        }

        void RevokeSelected()
        {
            if (clientsLv.SelectedItems.Count == 0 || clientsLv.SelectedItems[0].Tag == null)
            {
                Theme.Info(this, "Выберите устройство в списке.");
                return;
            }
            string id = clientsLv.SelectedItems[0].Tag.ToString();
            string name = clientsLv.SelectedItems[0].Text;
            if (!Theme.Ask(this, "Отключить устройство «" + name + "»? Оно больше не сможет менять настройки.")) return;
            ConfigStore.Update(c => c.PairedClients.RemoveAll(x => x.ClientId == id));
            Journal.Write(Environment.UserName, "Отключено удалённое устройство «" + name + "»");
            ReloadClients();
        }

        void SaveNetworkSilent()
        {
            if (loading) return;
            bool en = enabled.Checked;
            string name = Util.Empty(devName.Text) ? Environment.MachineName : devName.Text.Trim();
            int port = (int)lanPort.Value;
            string relay = (relayUrl.Text ?? "").Trim().TrimEnd('/');
            ConfigStore.Update(c => { c.RemoteEnabled = en; c.DeviceName = name; c.LanPort = port; c.RelayUrl = relay; });
        }

        void SaveNetwork()
        {
            SaveNetworkSilent();
            if (!Paths.Demo && Gui.IsAdmin()) Installer.EnsureFirewallRule((int)lanPort.Value);
            Theme.Info(this, L.T("Network settings & firewall rule saved.", "Сетевые настройки и правило брандмауэра сохранены.", "Мережеві налаштування та правило брандмауера збережено."));
        }
    }
}
