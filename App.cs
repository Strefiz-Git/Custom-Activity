using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

class MainForm : Form {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    readonly string dir = AppDomain.CurrentDomain.BaseDirectory;
    string ConfigPath { get { return Path.Combine(dir, "config.json"); } }
    Config cfg; readonly object gate = new object();
    ListBox list = new ListBox();
    TextBox name = new TextBox(), details = new TextBox(), state = new TextBox(), image = new TextBox(),
        b1 = new TextBox(), u1 = new TextBox(), b2 = new TextBox(), u2 = new TextBox(), appId = new TextBox();
    Label program = new Label(), status = new Label(), pName = new Label(), pText = new Label(), pButtons = new Label();
    CheckBox elapsed = new CheckBox(), enabled = new CheckBox(), startup = new CheckBox(), tray = new CheckBox();
    PictureBox picture = new PictureBox();
    Panel card = new Panel();
    NotifyIcon notify = new NotifyIcon();
    Profile edit = new Profile();
    volatile bool quitting; bool startHidden;
    Thread worker;

    public MainForm(bool hidden) {
        startHidden = hidden;
        string warning; cfg = Config.Load(ConfigPath, out warning);
        Text = "Presença"; ClientSize = new Size(940, 610); Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;

        Add(Title("Os meus programas"), 16, 14, 210, 28);
        Add(list, 16, 48, 210, 400); list.DisplayMember = "Text"; list.IntegralHeight = false;
        Add(Btn("Adicionar programa", ChooseWindow), 16, 456, 210, 32);
        Add(Btn("Apagar", Delete), 16, 494, 210, 30);

        Add(Title("Editar perfil"), 250, 14, 200, 28);
        Add(program, 250, 48, 370, 22); program.AutoEllipsis = true;
        Field("Nome mostrado", name, 72, 370);
        Field("Imagem ou GIF (arraste para a janela, ou cole um link)", image, 126, 270);
        Add(Btn("Escolher…", delegate {
            using (var d = new OpenFileDialog { Filter = "Imagens|*.png;*.jpg;*.jpeg;*.gif;*.webp" })
                if (d.ShowDialog() == DialogResult.OK) image.Text = d.FileName;
        }), 528, 144, 92, 26);
        Field("Texto extra (opcional)", details, 180, 370);
        Field("Segunda linha (opcional)", state, 234, 370);
        Field("Botão 1: texto", b1, 288, 130); Add(new Label { Text = "Link" }, 390, 288, 100, 18); Add(u1, 390, 306, 230, 24);
        Field("Botão 2: texto", b2, 342, 130); Add(new Label { Text = "Link" }, 390, 342, 100, 18); Add(u2, 390, 360, 230, 24);
        elapsed.Text = "Mostrar tempo decorrido"; Add(elapsed, 250, 398, 200, 24);
        enabled.Text = "Perfil ligado"; Add(enabled, 460, 398, 160, 24);
        Add(Btn("Guardar", Save), 250, 434, 180, 36);
        Add(Btn("Cancelar", delegate { Show(edit); }), 440, 434, 180, 36);

        Add(Title("Pré-visualização"), 644, 14, 260, 28);
        Add(card, 644, 48, 280, 422);
        picture.SizeMode = PictureBoxSizeMode.Zoom; picture.SetBounds(12, 12, 256, 256); card.Controls.Add(picture);
        pName.SetBounds(12, 278, 256, 22); pName.Font = new Font(Font, FontStyle.Bold);
        pText.SetBounds(12, 302, 256, 60); pButtons.SetBounds(12, 366, 256, 50);
        foreach (var l in new[] { pName, pText, pButtons }) { l.AutoEllipsis = true; l.UseMnemonic = false; card.Controls.Add(l); }

        Add(new Label { Text = "ID da aplicação Discord" }, 250, 486, 160, 22); Add(appId, 412, 483, 208, 24); appId.Text = cfg.applicationId;
        Add(Btn("Como obter?", delegate { Info("1. Abra discord.com/developers/applications e entre na sua conta.\n2. Carregue em New Application, dê um nome e confirme.\n3. Em General Information, copie o Application ID.\n4. Cole-o aqui. Só se faz uma vez.\n\nEste número não é uma palavra-passe."); }), 644, 481, 130, 28);
        startup.Text = "Arrancar com o Windows"; Add(startup, 250, 516, 200, 24);
        tray.Text = "Fechar para a bandeja"; Add(tray, 460, 516, 180, 24); tray.Checked = cfg.closeToTray;
        Add(Btn("Claro / escuro", delegate { cfg.theme = Dark() ? "light" : "dark"; Persist(); Theme(); }), 644, 514, 130, 28);
        status.Text = "A começar…"; Add(status, 16, 556, 908, 44);

        try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) startup.Checked = k != null && k.GetValue("Presenca") != null; } catch (Exception) { }
        startup.CheckedChanged += delegate {
            try { using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) {
                if (startup.Checked) k.SetValue("Presenca", "\"" + Application.ExecutablePath + "\" --tray"); else k.DeleteValue("Presenca", false);
            } } catch (Exception ex) { Info("Não consegui alterar o arranque: " + ex.Message); }
        };
        tray.CheckedChanged += delegate { cfg.closeToTray = tray.Checked; Persist(); };
        appId.TextChanged += delegate { var v = appId.Text.Trim(); if (v.Length >= 17 && v.All(char.IsDigit)) { lock (gate) cfg.applicationId = v; Persist(); } };
        foreach (var t in new[] { name, details, state, b1, b2 }) t.TextChanged += delegate { Preview(); };
        image.TextChanged += delegate { Picture(); };
        list.SelectedIndexChanged += delegate { var i = list.SelectedItem as Item; if (i != null) Show(i.P); };

        AllowDrop = true;
        DragEnter += (o, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (o, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) image.Text = f[0]; };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir", null, delegate { Restore(); });
        menu.Items.Add("Sair", null, delegate { quitting = true; Close(); });
        notify.Icon = SystemIcons.Application; notify.Text = "Presença"; notify.ContextMenuStrip = menu; notify.Visible = true;
        notify.DoubleClick += delegate { Restore(); };
        Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
        FormClosing += (o, e) => {
            if (!quitting && cfg.closeToTray && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            else { quitting = true; if (worker != null) worker.Join(1500); notify.Visible = false; }
        };
        Refill(cfg.profiles.FirstOrDefault()); Theme();
        Shown += delegate {
            worker = new Thread(Work) { IsBackground = true }; worker.Start();
            if (startHidden) Hide();
            if (warning != null) Info(warning);
        };
    }

    class Item { public Profile P; public string Text { get { return (P.enabled ? "● " : "○ ") + P.name; } } }
    void Add(Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); Controls.Add(c); }
    Label Title(string t) { return new Label { Text = t, Font = new Font("Segoe UI Semibold", 12f) }; }
    Button Btn(string t, EventHandler h) { var b = new Button { Text = t, FlatStyle = FlatStyle.Flat }; b.Click += h; return b; }
    void Field(string label, TextBox t, int y, int w) { Add(new Label { Text = label }, 250, y, t == b1 || t == b2 ? 130 : 370, 18); Add(t, 250, y + 18, w, 24); }
    void Info(string s) { MessageBox.Show(this, s, "Presença"); }
    void Restore() { startHidden = false; Show(); WindowState = FormWindowState.Normal; Activate(); }
    void Persist() { try { lock (gate) cfg.Save(ConfigPath); } catch (Exception ex) { Info("Não consegui guardar. Ponha o programa numa pasta normal (ex.: Documentos).\n" + ex.Message); } }

    bool Dark() {
        if (cfg.theme != "auto") return cfg.theme == "dark";
        try { return Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1), 0); }
        catch (Exception) { return false; }
    }
    void Theme() {
        bool d = Dark();
        BackColor = d ? Color.FromArgb(30, 31, 36) : Color.FromArgb(246, 247, 251);
        ForeColor = d ? Color.FromArgb(235, 236, 240) : Color.FromArgb(32, 34, 40);
        Colorize(this, d ? Color.FromArgb(45, 47, 54) : Color.White);
    }
    void Colorize(Control root, Color surface) {
        foreach (Control c in root.Controls) {
            c.ForeColor = ForeColor;
            if (c is TextBox || c is ListBox || c is Panel || c is Button) c.BackColor = surface;
            var b = c as Button;
            if (b != null) { b.FlatAppearance.BorderColor = Color.FromArgb(128, 130, 145); if (b.Text == "Guardar" || b.Text == "Adicionar programa") { b.BackColor = Color.FromArgb(88, 101, 242); b.ForeColor = Color.White; b.FlatAppearance.BorderSize = 0; } }
            Colorize(c, surface);
        }
    }

    void Refill(Profile select) {
        list.Items.Clear();
        foreach (var p in cfg.profiles) list.Items.Add(new Item { P = p });
        var i = cfg.profiles.IndexOf(select);
        if (i >= 0) list.SelectedIndex = i; else Show(new Profile());
    }
    void Show(Profile p) {
        edit = p;
        program.Text = p.process == "" ? "Comece em “Adicionar programa”." : "Programa: " + p.process + ".exe";
        name.Text = p.name; details.Text = p.details; state.Text = p.state;
        image.Text = p.imageFile != "" ? Path.Combine(dir, p.imageFile) : p.imageUrl;
        b1.Text = p.button1; u1.Text = p.url1; b2.Text = p.button2; u2.Text = p.url2;
        elapsed.Checked = p.showElapsed; enabled.Checked = p.enabled;
        Preview(); Picture();
    }
    void Preview() {
        pName.Text = name.Text == "" ? "(nome)" : name.Text;
        pText.Text = details.Text + "\n" + state.Text + (elapsed.Checked ? "\n00:12 decorridos" : "");
        var b = string.Join("\n", new[] { b1.Text, b2.Text }.Where(x => x != "").Select(x => "[ " + x + " ]").ToArray());
        pButtons.Text = b == "" ? "" : b + "  (só os outros veem)";
    }
    void Picture() {
        picture.Image = null;
        try { if (File.Exists(image.Text)) picture.Image = Image.FromStream(new MemoryStream(File.ReadAllBytes(image.Text))); }
        catch (Exception) { } // WebP não tem pré-visualização no GDI+
    }

    void Delete(object o, EventArgs e) {
        var i = list.SelectedItem as Item;
        if (i == null || MessageBox.Show(this, "Apagar o perfil “" + i.P.name + "”?", "Presença", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        lock (gate) cfg.profiles.Remove(i.P);
        Persist(); Refill(cfg.profiles.FirstOrDefault());
    }

    void ChooseWindow(object o, EventArgs e) {
        var f = new Form { Text = "Escolher programa", ClientSize = new Size(520, 440), StartPosition = FormStartPosition.CenterParent, Font = Font };
        var v = new ListView { View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.None, MultiSelect = false, SmallImageList = new ImageList { ImageSize = new Size(20, 20) } };
        v.Columns.Add("Janela", 490); v.SetBounds(8, 8, 504, 384);
        foreach (var p in Process.GetProcesses()) {
            try {
                if (p.MainWindowHandle == IntPtr.Zero || p.MainWindowTitle == "" || p.Id == Process.GetCurrentProcess().Id) continue;
                string path = ""; Icon icon = SystemIcons.Application;
                try { path = p.MainModule.FileName; icon = Icon.ExtractAssociatedIcon(path); } catch (Exception) { }
                v.SmallImageList.Images.Add(icon);
                v.Items.Add(new ListViewItem(p.MainWindowTitle + "  (" + p.ProcessName + ")", v.SmallImageList.Images.Count - 1) { Tag = new[] { p.ProcessName, path, p.MainWindowTitle } });
            } catch (Exception) { }
        }
        string[] chosen = null;
        EventHandler ok = delegate { if (v.SelectedItems.Count > 0) { chosen = (string[])v.SelectedItems[0].Tag; f.Close(); } };
        v.DoubleClick += ok;
        var use = Btn("Usar este", ok); use.SetBounds(8, 400, 160, 32);
        var browse = Btn("Procurar .exe…", delegate {
            using (var d = new OpenFileDialog { Filter = "Programas|*.exe" })
                if (d.ShowDialog() == DialogResult.OK) { var n = Path.GetFileNameWithoutExtension(d.FileName); chosen = new[] { n, d.FileName, n }; f.Close(); }
        }); browse.SetBounds(352, 400, 160, 32);
        f.Controls.AddRange(new Control[] { v, use, browse });
        using (f) f.ShowDialog(this);
        if (chosen == null) return;
        list.ClearSelected();
        var title = chosen[2].Length > 128 ? chosen[2].Substring(0, 128) : chosen[2];
        Show(new Profile { process = chosen[0], exePath = chosen[1], name = title });
    }

    void Save(object o, EventArgs e) {
        var p = new Profile { process = edit.process, exePath = edit.exePath, name = name.Text.Trim(), details = details.Text.Trim(), state = state.Text.Trim(),
            button1 = b1.Text.Trim(), url1 = u1.Text.Trim(), button2 = b2.Text.Trim(), url2 = u2.Text.Trim(), showElapsed = elapsed.Checked, enabled = enabled.Checked };
        var src = image.Text.Trim();
        var isFile = src != "" && File.Exists(src);
        if (!isFile) p.imageUrl = src;
        var problem = Logic.Validate(p);
        if (problem != null) { Info(problem); return; }
        try {
            Cursor = Cursors.WaitCursor;
            if (isFile && edit.imageFile != "" && Path.GetFullPath(src) == Path.GetFullPath(Path.Combine(dir, edit.imageFile)) && edit.imageUrl != "") {
                p.imageFile = edit.imageFile; p.imageUrl = edit.imageUrl;
            } else if (isFile) {
                if (new FileInfo(src).Length > 10000000) throw new Exception("A imagem tem mais de 10 MB. Escolha uma mais pequena.");
                var bytes = File.ReadAllBytes(src); var kind = Images.Kind(bytes);
                if (kind == null) throw new Exception("Use uma imagem PNG, JPG, GIF ou WebP. Vídeos não funcionam.");
                if (MessageBox.Show(this, "A imagem vai ser enviada para o site Catbox e fica ONLINE: quem tiver o link pode vê-la, e pode não ser possível apagá-la.\n\nEnviar?", "Presença", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                if (kind == "png" || kind == "jpg") bytes = Strip(bytes, kind);
                p.imageUrl = Images.Upload(bytes, kind);
                Directory.CreateDirectory(Path.Combine(dir, "assets"));
                p.imageFile = Path.Combine("assets", Guid.NewGuid().ToString("N") + "." + kind);
                File.WriteAllBytes(Path.Combine(dir, p.imageFile), bytes);
            } else if (src != "" && src != edit.imageUrl) Images.Download(src);
        } catch (Exception ex) {
            Info("A imagem falhou: " + (ex.InnerException ?? ex).Message); return;
        } finally { Cursor = Cursors.Default; }
        lock (gate) {
            var i = cfg.profiles.IndexOf(edit);
            if (i >= 0) cfg.profiles[i] = p; else cfg.profiles.Add(p);
            cfg.applicationId = appId.Text.Trim();
        }
        Persist(); Refill(p);
        if (!cfg.duplicateGuideShown) {
            Info("Para não aparecerem duas atividades:\nno Discord, abra Definições > Jogos registados e desligue a deteção deste programa (ou remova-o).");
            cfg.duplicateGuideShown = true; Persist();
        }
    }
    static byte[] Strip(byte[] data, string kind) { // recria a imagem sem metadados (localização, etc.)
        using (var src = Image.FromStream(new MemoryStream(data))) {
            if (Array.IndexOf(src.PropertyIdList, 0x112) >= 0) {
                int o = src.GetPropertyItem(0x112).Value[0];
                if (o == 3) src.RotateFlip(RotateFlipType.Rotate180FlipNone);
                if (o == 6) src.RotateFlip(RotateFlipType.Rotate90FlipNone);
                if (o == 8) src.RotateFlip(RotateFlipType.Rotate270FlipNone);
            }
            using (var copy = new Bitmap(src)) using (var m = new MemoryStream()) {
                copy.Save(m, kind == "png" ? ImageFormat.Png : ImageFormat.Jpeg); return m.ToArray();
            }
        }
    }

    void Status(string s) { try { BeginInvoke((Action)(() => status.Text = s)); } catch (Exception) { } }

    void Work() {
        Rpc rpc = null; Profile last = null; string sent = "", connectedId = ""; long start = 0; var resend = DateTime.MinValue;
        int me = Process.GetCurrentProcess().Id;
        while (!quitting) {
            try {
                var running = new HashSet<string>(); string front = ""; uint fp;
                GetWindowThreadProcessId(GetForegroundWindow(), out fp);
                foreach (var pr in Process.GetProcesses()) using (pr) {
                    var n = pr.ProcessName.ToLowerInvariant(); running.Add(n); if (pr.Id == fp) front = n;
                }
                Profile p; string id;
                lock (gate) { p = Logic.Pick(cfg.profiles, running, front, last); id = cfg.applicationId; }
                if (p != last) { start = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); resend = DateTime.MinValue; }
                last = p;
                if (id == "") Status("Falta o ID da aplicação Discord (veja “Como obter?”).");
                else {
                    var activity = p == null ? null : Logic.Activity(p, start);
                    var key = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(activity);
                    if (id != connectedId && rpc != null) { rpc.Dispose(); rpc = null; }
                    // reenviar de 15 em 15 s também deteta um Discord fechado ou reiniciado
                    if (rpc == null || key != sent || DateTime.UtcNow > resend) {
                        if (rpc == null) { rpc = Rpc.Connect(id); connectedId = id; }
                        rpc.SetActivity(me, activity); sent = key; resend = DateTime.UtcNow.AddSeconds(15);
                    }
                    Status("Discord: ligado. " + (p == null ? "Nenhum programa com perfil está aberto." : "A mostrar: " + p.name));
                }
            } catch (Exception ex) {
                if (rpc != null) rpc.Dispose(); rpc = null; Status(ex.Message);
                for (int i = 0; i < 50 && !quitting; i++) Thread.Sleep(100);
            }
            for (int i = 0; i < 20 && !quitting; i++) Thread.Sleep(100);
        }
        if (rpc != null) { try { rpc.SetActivity(me, null); } catch (Exception) { } rpc.Dispose(); }
    }

    
}
static class Program {
    [STAThread] static void Main(string[] args) {
        bool first;
        using (new Mutex(true, "PresencaDiscordApp", out first)) {
            if (!first) { MessageBox.Show("A Presença já está aberta (veja junto ao relógio)."); return; }
            Application.EnableVisualStyles();
            Application.Run(new MainForm(args.Contains("--tray")));
        }
    }
}
