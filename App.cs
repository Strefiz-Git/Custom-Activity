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
    ListView open = new ListView { View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.None, MultiSelect = false, SmallImageList = new ImageList { ImageSize = new Size(20, 20) } };
    Button toggle, themeButton; Color accent, surface, border; Label note = new Label(); string openKey = "", log = "Ainda não foi enviado nada."; int pictureRequest; volatile bool scanning; string lastStatus = ""; readonly Dictionary<string, Icon> icons = new Dictionary<string, Icon>();
    TextBox name = new TextBox(), details = new TextBox(), state = new TextBox(), image = new TextBox(),
        hover = new TextBox(), b1 = new TextBox(), u1 = new TextBox(), b2 = new TextBox(), u2 = new TextBox(), appId = new TextBox();
    Label program = new Label(), status = new Label(), pName = new Label(), pText = new Label(), pButtons = new Label(), pHover = new Label();
    CheckBox elapsed = new CheckBox(), enabled = new CheckBox(), startup = new CheckBox(), tray = new CheckBox();
    PictureBox picture = new PictureBox();
    Panel card = new Panel();
    NotifyIcon notify = new NotifyIcon();
    Profile edit = new Profile();
    string program_ = "", exe = ""; bool changing; Button change; CheckBox always = new CheckBox();
    volatile bool quitting; bool startHidden;
    Thread worker;

    public MainForm(bool hidden) {
        startHidden = hidden;
        string warning; cfg = Config.Load(ConfigPath, out warning);
        if (warning != null) Log.Write(warning);
        Text = "Presença"; ClientSize = new Size(940, 664); Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;

        Add(Title("Perfis guardados"), 16, 14, 210, 28);
        Add(list, 16, 48, 210, 150); list.DisplayMember = "Text"; list.IntegralHeight = false;
        list.DrawMode = DrawMode.OwnerDrawFixed; list.ItemHeight = 22; list.DrawItem += DrawProfile;
        Add(Btn("Novo sem programa", delegate { list.ClearSelected(); Show(new Profile { always = true }); name.Focus(); }), 16, 204, 138, 28);
        Add(Btn("Apagar", Delete), 160, 204, 66, 28);
        Add(new Label { Text = "Programas abertos (clique num)" }, 16, 244, 210, 20);
        open.Columns.Add("Janela", 185); Add(open, 16, 266, 210, 284);
        open.MouseClick += (o, e) => { var i = open.GetItemAt(e.X, e.Y); if (i != null) Choose((string[])i.Tag); };
        open.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter && open.SelectedItems.Count > 0) Choose((string[])open.SelectedItems[0].Tag); };
        Add(Btn("Procurar .exe…", Browse), 16, 556, 210, 30);
        var timer = new System.Windows.Forms.Timer { Interval = 3000 }; timer.Tick += delegate { if (Visible) RefreshOpen(); }; timer.Start();

        Add(Title("Editar perfil"), 250, 14, 200, 28);
        Add(program, 250, 48, 250, 22); program.AutoEllipsis = true;
        change = Btn("Mudar programa", delegate { changing = !changing; ShowProgram(); }); Add(change, 506, 44, 114, 26);
        Field("Nome mostrado", name, 72, 370);
        Field("Imagem ou GIF (arraste para a janela, ou cole um link)", image, 126, 270);
        Add(Btn("Escolher…", delegate {
            using (var d = new OpenFileDialog { Filter = "Imagens|*.png;*.jpg;*.jpeg;*.gif;*.webp" })
                if (d.ShowDialog() == DialogResult.OK) image.Text = d.FileName;
        }), 528, 144, 92, 26);
        Field("Texto ao passar o rato na imagem (vazio = nome)", hover, 180, 370);
        Field("Texto extra (opcional)", details, 234, 370);
        Field("Segunda linha (opcional)", state, 288, 370);
        Field("Botão 1: texto", b1, 342, 130); Add(new Label { Text = "Link" }, 390, 342, 100, 18); Add(u1, 390, 360, 230, 24);
        Field("Botão 2: texto", b2, 396, 130); Add(new Label { Text = "Link" }, 390, 396, 100, 18); Add(u2, 390, 414, 230, 24);
        elapsed.Text = "Mostrar tempo decorrido"; Add(elapsed, 250, 446, 200, 22);
        enabled.Text = "Usar este perfil"; Add(enabled, 460, 446, 160, 22);
        always.Text = "Sempre ativa (mesmo com o programa fechado)"; Add(always, 250, 469, 370, 22);
        Add(Btn("Guardar", Save), 250, 495, 130, 34);
        Add(Btn("Guardar como novo", delegate { edit = new Profile { process = program_, exePath = exe, imageFile = edit.imageFile, imageUrl = edit.imageUrl, imageLinked = edit.imageLinked }; Save(null, null); }), 386, 495, 144, 34);
        Add(Btn("Cancelar", delegate { Show(edit); }), 536, 495, 84, 34);

        Add(Title("Pré-visualização"), 644, 14, 260, 28);
        Add(card, 644, 48, 280, 476);
        note.SetBounds(12, 100, 256, 80); note.TextAlign = ContentAlignment.MiddleCenter; note.UseMnemonic = false; card.Controls.Add(note);
        picture.SizeMode = PictureBoxSizeMode.Zoom; picture.SetBounds(12, 12, 256, 256); card.Controls.Add(picture);
        pName.SetBounds(12, 278, 256, 22); pName.Font = new Font(Font, FontStyle.Bold);
        pText.SetBounds(12, 302, 256, 60); pButtons.SetBounds(12, 366, 256, 50);
        pHover.SetBounds(12, 424, 256, 40);
        foreach (var l in new[] { pName, pText, pButtons, pHover }) { l.AutoEllipsis = true; l.UseMnemonic = false; card.Controls.Add(l); }

        Add(new Label { Text = "ID da aplicação Discord" }, 250, 540, 160, 22); Add(appId, 412, 537, 208, 24); appId.Text = cfg.applicationId;
        Add(Btn("Como obter?", delegate { Info("1. Abra discord.com/developers/applications e entre na sua conta.\n2. Carregue em New Application, dê um nome e confirme.\n3. Em General Information, copie o Application ID.\n4. Cole-o aqui. Só se faz uma vez.\n\nEste número não é uma palavra-passe."); }), 644, 535, 130, 28);
        startup.Text = "Arrancar com o Windows"; Add(startup, 250, 570, 200, 24);
        tray.Text = "Fechar para a bandeja"; Add(tray, 460, 570, 180, 24); tray.Checked = cfg.closeToTray;
        themeButton = Btn("", delegate { cfg.theme = Logic.NextTheme(CurrentTheme()); Persist(); Theme(); }); Add(themeButton, 644, 568, 130, 28);
        toggle = Btn("", delegate { SetActive(!cfg.active); }); Add(toggle, 644, 604, 280, 40);
        Add(Btn("Copiar diagnóstico", delegate { try { Clipboard.SetText(log); Info("Copiado. Cole-o numa mensagem com Ctrl+V."); } catch (Exception ex) { Info("Não consegui copiar: " + ex.Message); } }), 486, 610, 148, 30);
        status.Text = "A começar…"; Add(status, 16, 610, 460, 48);

        try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) startup.Checked = k != null && k.GetValue("Presenca") != null; } catch (Exception) { }
        startup.CheckedChanged += delegate {
            try { using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) {
                if (startup.Checked) k.SetValue("Presenca", "\"" + Application.ExecutablePath + "\" --tray"); else k.DeleteValue("Presenca", false);
            } } catch (Exception ex) { Info("Não consegui alterar o arranque: " + ex.Message); }
        };
        tray.CheckedChanged += delegate { cfg.closeToTray = tray.Checked; Persist(); };
        appId.TextChanged += delegate { var v = appId.Text.Trim(); if (v.Length >= 17 && v.All(char.IsDigit)) { lock (gate) cfg.applicationId = v; Persist(); } };
        foreach (var t in new[] { name, hover, details, state, b1, b2 }) t.TextChanged += delegate { Preview(); };
        image.TextChanged += delegate { Picture(); };
        list.SelectedIndexChanged += delegate { var i = list.SelectedItem as Item; if (i != null) Show(i.P); };

        always.CheckedChanged += delegate { ShowProgram(); };
        AllowDrop = true;
        DragEnter += (o, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (o, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) image.Text = f[0]; };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir", null, delegate { Restore(); });
        menu.Items.Add("Ligar / desligar atividade", null, delegate { SetActive(!cfg.active); });
        menu.Items.Add("Sair", null, delegate { quitting = true; Close(); });
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { Icon = SystemIcons.Application; }
        notify.Icon = Icon; notify.Text = "Presença"; notify.ContextMenuStrip = menu; notify.Visible = true;
        notify.DoubleClick += delegate { Restore(); };
        Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
        FormClosing += (o, e) => {
            if (!quitting && cfg.closeToTray && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            else { quitting = true; if (worker != null) worker.Join(1500); notify.Visible = false; }
        };
        Refill(cfg.profiles.FirstOrDefault()); Theme(); SetActive(cfg.active);
        Shown += delegate {
            RefreshOpen();
            // regista quando a janela fica parada
            var beat = Stopwatch.StartNew();
            var watch = new System.Windows.Forms.Timer { Interval = 100 };
            watch.Tick += delegate { if (beat.ElapsedMilliseconds > 400) Log.Write("A janela esteve parada " + beat.ElapsedMilliseconds + " ms"); beat.Restart(); };
            watch.Start();
            worker = new Thread(Work) { IsBackground = true }; worker.Start();
            new Thread(Renew) { IsBackground = true }.Start();
            if (startHidden) Hide();
            if (warning != null) Info(warning);
        };
    }

    class Item { public Profile P; public string Text { get { return (P.enabled ? "● " : "○ ") + P.name + "  (" + (P.process == "" ? "sem programa" : P.process + (P.always ? ", sempre" : "")) + ")"; } } }
    void Add(Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); Controls.Add(c); }
    Label Title(string t) { return new Label { Text = t, Font = new Font("Segoe UI Semibold", 12f) }; }
    Button Btn(string t, EventHandler h) { var b = new Button { Text = t, FlatStyle = FlatStyle.Flat }; b.Click += h; return b; }
    void Field(string label, TextBox t, int y, int w) { Add(new Label { Text = label }, 250, y, t == b1 || t == b2 ? 130 : 370, 18); Add(t, 250, y + 18, w, 24); }
    void Info(string s) { Log.Write("Aviso mostrado: " + s); MessageBox.Show(this, s, "Presença"); }
    void Restore() { startHidden = false; Show(); WindowState = FormWindowState.Normal; Activate(); }
    void Persist() { try { lock (gate) cfg.Save(ConfigPath); } catch (Exception ex) { Info("Não consegui guardar. Ponha o programa numa pasta normal (ex.: Documentos).\n" + ex.Message); } }

    string CurrentTheme() { // "auto" segue o Windows até se escolher um tema
        if (cfg.theme == "light" || cfg.theme == "pink" || cfg.theme == "dark") return cfg.theme;
        try { return Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1), 0) ? "dark" : "light"; }
        catch (Exception) { return "light"; }
    }
    void Theme() {
        var t = CurrentTheme();
        accent = Color.FromArgb(88, 101, 242); border = Color.FromArgb(128, 130, 145);
        if (t == "dark") { BackColor = Color.FromArgb(30, 31, 36); ForeColor = Color.FromArgb(235, 236, 240); surface = Color.FromArgb(45, 47, 54); }
        else if (t == "pink") {
            BackColor = Color.FromArgb(255, 222, 235); ForeColor = Color.FromArgb(84, 28, 56); surface = Color.FromArgb(255, 244, 249);
            accent = Color.FromArgb(207, 45, 115); border = Color.FromArgb(224, 122, 164);
        } else { BackColor = Color.FromArgb(246, 247, 251); ForeColor = Color.FromArgb(32, 34, 40); surface = Color.White; }
        themeButton.Text = "Tema: " + (t == "dark" ? "escuro" : t == "pink" ? "rosa" : "claro");
        Colorize(this);
        PaintToggle();
        list.Invalidate();
    }
    void Colorize(Control root) {
        foreach (Control c in root.Controls) {
            c.ForeColor = ForeColor;
            if (c is TextBox || c is ListBox || c is Panel || c is Button || c is ListView) c.BackColor = surface;
            var b = c as Button;
            if (b != null) {
                b.FlatAppearance.BorderColor = border; b.FlatAppearance.BorderSize = 1;
                if (b.Text == "Guardar") { b.BackColor = accent; b.ForeColor = Color.White; b.FlatAppearance.BorderSize = 0; }
            }
            Colorize(c);
        }
    }
    void PaintToggle() {
        toggle.Text = cfg.active ? "Atividade LIGADA (clique para desligar)" : "Atividade DESLIGADA (clique para ligar)";
        toggle.BackColor = cfg.active ? accent : surface;
        toggle.ForeColor = cfg.active ? Color.White : ForeColor;
        toggle.FlatAppearance.BorderSize = cfg.active ? 0 : 1;
    }
    void DrawProfile(object o, DrawItemEventArgs e) { // seleção com a cor do tema
        if (e.Index < 0) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? accent : surface)) e.Graphics.FillRectangle(back, e.Bounds);
        TextRenderer.DrawText(e.Graphics, ((Item)list.Items[e.Index]).Text, e.Font, e.Bounds, selected ? Color.White : ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }

    void Refill(Profile select) {
        list.Items.Clear();
        foreach (var p in cfg.profiles) list.Items.Add(new Item { P = p });
        var i = cfg.profiles.IndexOf(select);
        if (i >= 0) list.SelectedIndex = i; else Show(new Profile());
    }
    void Show(Profile p) {
        edit = p;
        program_ = p.process; exe = p.exePath; changing = false; ShowProgram();
        name.Text = p.name; hover.Text = p.imageText ?? ""; details.Text = p.details; state.Text = p.state;
        image.Text = p.imageFile != "" && !p.imageLinked ? Path.Combine(dir, p.imageFile) : p.imageUrl;
        b1.Text = p.button1; u1.Text = p.url1; b2.Text = p.button2; u2.Text = p.url2;
        elapsed.Checked = p.showElapsed; enabled.Checked = p.enabled; always.Checked = p.always;
        ShowProgram();
        Preview(); Picture();
    }
    void ShowProgram() {
        program.Text = changing ? "Clique no novo programa, à esquerda." :
            program_ != "" ? "Programa: " + program_ + ".exe" :
            always.Checked ? "Sem programa: aparece sempre." : "Escolha um programa aberto, à esquerda.";
        change.Text = changing ? "Não mudar" : program_ == "" ? "Pôr programa" : "Mudar programa";
        change.Visible = program_ != "" || always.Checked;
    }
    void Preview() {
        pName.Text = name.Text == "" ? "(nome)" : name.Text;
        pHover.Text = "Ao passar o rato: " + (hover.Text == "" ? pName.Text : hover.Text.Trim() == "" ? "(em branco)" : hover.Text);
        pText.Text = details.Text + "\n" + state.Text + (elapsed.Checked ? "\n00:12 decorridos" : "");
        var b = string.Join("\n", new[] { b1.Text, b2.Text }.Where(x => x != "").Select(x => "[ " + x + " ]").ToArray());
        pButtons.Text = b == "" ? "" : b + "  (só os outros veem)";
    }
    void Picture() {
        var src = Logic.Https(image.Text.Trim()); var request = ++pictureRequest;
        picture.Image = null; picture.Visible = false; note.Visible = true;
        note.Text = src == "" ? "Sem imagem" : "A carregar…";
        if (src == "") return;
        if (Logic.IsAssetKey(src)) { note.Text = "Imagem do portal: " + src + "\n(sem pré-visualização)"; return; }
        ThreadPool.QueueUserWorkItem(delegate {
            Thread.Sleep(400); // espera que se acabe de escrever o link
            if (request != pictureRequest) return;
            Image img = null; string error = "Não é um link nem um ficheiro válido.";
            try {
                byte[] bytes = File.Exists(src) ? File.ReadAllBytes(src) : Logic.IsWebUrl(src) ? Images.Download(src) : null;
                if (bytes != null) {
                    if (Images.Kind(bytes) == "webp") error = "WebP: sem pré-visualização.";
                    else img = Image.FromStream(new MemoryStream(bytes));
                }
            } catch (Exception ex) { error = (ex.InnerException ?? ex).Message; }
            try { BeginInvoke((Action)(() => {
                if (request != pictureRequest) return;
                picture.Image = img; picture.Visible = img != null; note.Visible = img == null; note.Text = error;
            })); } catch (Exception) { }
        });
    }
    void SetActive(bool on) {
        lock (gate) cfg.active = on;
        PaintToggle();
        Persist();
    }

    void Delete(object o, EventArgs e) {
        var i = list.SelectedItem as Item;
        if (i == null || MessageBox.Show(this, "Apagar o perfil “" + i.P.name + "”?", "Presença", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        lock (gate) cfg.profiles.Remove(i.P);
        Persist(); Refill(cfg.profiles.FirstOrDefault());
    }

    // Ler processos e ícones é lento: faz-se em segundo plano para a janela não parar.
    void RefreshOpen() {
        if (scanning) return;
        scanning = true;
        ThreadPool.QueueUserWorkItem(delegate {
            try {
                var clock = Stopwatch.StartNew();
                var found = new List<string[]>(); var pictures = new List<Icon>(); int me = Process.GetCurrentProcess().Id;
                foreach (var p in Process.GetProcesses()) using (p) {
                    try {
                        if (p.MainWindowHandle == IntPtr.Zero || p.MainWindowTitle == "" || p.Id == me) continue;
                        string path = ""; try { path = p.MainModule.FileName; } catch (Exception) { }
                        Icon icon;
                        if (!icons.TryGetValue(path, out icon)) {
                            icon = SystemIcons.Application;
                            try { if (path != "") icon = Icon.ExtractAssociatedIcon(path); } catch (Exception) { }
                            icons[path] = icon;
                        }
                        found.Add(new[] { p.ProcessName, path, p.MainWindowTitle }); pictures.Add(icon);
                    } catch (Exception) { }
                }
                if (clock.ElapsedMilliseconds > 500) Log.Write("Ler os programas abertos demorou " + clock.ElapsedMilliseconds + " ms");
                BeginInvoke((Action)(() => FillOpen(found, pictures)));
            } catch (Exception ex) { Log.Write("Lista de programas: " + ex.Message); scanning = false; }
        });
    }
    void FillOpen(List<string[]> found, List<Icon> pictures) {
        scanning = false;
        var key = string.Join("|", found.Select(x => x[0] + x[2]).ToArray());
        if (key == openKey) return;
        openKey = key; open.BeginUpdate(); open.Items.Clear(); open.SmallImageList.Images.Clear();
        for (int i = 0; i < found.Count; i++) {
            open.SmallImageList.Images.Add(pictures[i]);
            open.Items.Add(new ListViewItem(found[i][2], i) { Tag = found[i], ToolTipText = found[i][2] });
        }
        open.ShowItemToolTips = true; open.EndUpdate();
    }
    void Choose(string[] x) { // abre o perfil do programa, ou começa um novo
        if (changing) { program_ = x[0]; exe = x[1]; changing = false; ShowProgram(); return; } // só grava em "Guardar"
        var saved = cfg.profiles.Where(p => p.process == x[0]).OrderByDescending(p => p.enabled).FirstOrDefault();
        if (saved != null) { list.ClearSelected(); Refill(saved); }
        else { list.ClearSelected(); Show(new Profile { process = x[0], exePath = x[1], name = x[2].Length > 128 ? x[2].Substring(0, 128) : x[2] }); }
    }
    void Browse(object o, EventArgs e) {
        using (var d = new OpenFileDialog { Filter = "Programas|*.exe" })
            if (d.ShowDialog() == DialogResult.OK) { var n = Path.GetFileNameWithoutExtension(d.FileName); Choose(new[] { n, d.FileName, n }); }
    }

    void Save(object o, EventArgs e) {
        var p = new Profile { process = program_, exePath = exe, always = always.Checked, name = name.Text.Trim(), imageText = hover.Text, details = details.Text.Trim(), state = state.Text.Trim(),
            button1 = b1.Text.Trim(), url1 = u1.Text.Trim(), button2 = b2.Text.Trim(), url2 = u2.Text.Trim(), showElapsed = elapsed.Checked, enabled = enabled.Checked };
        var src = Logic.Https(image.Text.Trim());
        var isFile = src != "" && File.Exists(src);
        if (!isFile) p.imageUrl = src;
        var problem = Logic.Validate(p);
        if (problem != null) { Info(problem); return; }
        var saving = Stopwatch.StartNew();
        try {
            Cursor = Cursors.WaitCursor;
            if (isFile && edit.imageFile != "" && Path.GetFullPath(src) == Path.GetFullPath(Path.Combine(dir, edit.imageFile)) && edit.imageUrl != "" && !edit.imageUrl.Contains("catbox.moe")) {
                p.imageFile = edit.imageFile; p.imageUrl = edit.imageUrl; p.imageLinked = edit.imageLinked;
            } else if (isFile) {
                if (new FileInfo(src).Length > 10000000) throw new Exception("A imagem tem mais de 10 MB. Escolha uma mais pequena.");
                if (!Host(File.ReadAllBytes(src), p)) return;
            } else if (Logic.IsDiscordLink(src)) {
                if (!Host(Images.Download(src), p)) return;
            } else if (Logic.IsWebUrl(src)) {
                p.imageLinked = true;
                if (src == edit.imageUrl && Images.HasCopy(dir, edit)) p.imageFile = edit.imageFile;
                else try {
                    var bytes = Images.Download(src);
                    p.imageFile = Images.Store(dir, bytes, Images.Kind(bytes));
                } catch (Exception ex) {
                    if (src != edit.imageUrl) throw;
                    Log.Write("Cópia da imagem: " + (ex.InnerException ?? ex).Message); // o link já estava guardado
                }
            }
        } catch (Exception ex) {
            Log.Write("Guardar: " + ex);
            Info("A imagem falhou: " + (ex.InnerException ?? ex).Message); return;
        } finally { Cursor = Cursors.Default; Log.Write("Guardar demorou " + saving.ElapsedMilliseconds + " ms"); }
        lock (gate) {
            var i = cfg.profiles.IndexOf(edit);
            if (i >= 0) cfg.profiles[i] = p; else cfg.profiles.Add(p);
            cfg.applicationId = appId.Text.Trim();
            Logic.UseOnly(cfg.profiles, p);
        }
        Persist(); Refill(p);
        if (!cfg.duplicateGuideShown && p.process != "") {
            Info("Para não aparecerem duas atividades:\nno Discord, abra Definições > Jogos registados e desligue a deteção deste programa (ou remova-o).");
            cfg.duplicateGuideShown = true; Persist();
        }
    }
    bool Host(byte[] bytes, Profile p) {
        var kind = Images.Kind(bytes);
        if (kind == null) throw new Exception("Use uma imagem PNG, JPG, GIF ou WebP. Vídeos não funcionam.");
        if (bytes.Length > 10000000) throw new Exception("A imagem tem mais de 10 MB. Escolha uma mais pequena.");
        if (MessageBox.Show(this, "A imagem vai ser enviada para o site x0.at (ou para o Catbox, se o x0.at falhar) e fica ONLINE: quem tiver o link pode vê-la, e não a consegue apagar daqui.\n\nOs links são temporários: quando um expirar, a app volta a enviar a imagem sozinha.\n\n(Os links do Discord expiram, por isso também têm de ser enviados.)\n\nEnviar?", "Presença", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return false;
        if (kind == "png" || kind == "jpg") bytes = Strip(bytes, kind);
        p.imageUrl = Images.Upload(bytes, kind);
        p.imageFile = Images.Store(dir, bytes, kind);
        return true;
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

    // No arranque e de 6 em 6 horas: copia para assets/ os links que faltam e volta a enviar as imagens cujo link expirou.
    void Renew() {
        while (!quitting) {
            List<Profile> all; lock (gate) all = cfg.profiles.ToList();
            foreach (var p in all) {
                if (quitting) return;
                try {
                    if (Images.NeedsCopy(dir, p)) {
                        var link = p.imageUrl; var bytes = Images.Download(link);
                        var copy = Images.Store(dir, bytes, Images.Kind(bytes));
                        lock (gate) { p.imageFile = copy; p.imageLinked = true; }
                        BeginInvoke((Action)Persist);
                        continue;
                    }
                    if (p.imageLinked || p.imageFile == "" || !p.imageUrl.StartsWith("https://x0.at/") || !Images.Gone(p.imageUrl)) continue;
                    var file = Path.Combine(dir, p.imageFile);
                    var url = Images.Upload(File.ReadAllBytes(file), Path.GetExtension(file).Substring(1));
                    lock (gate) p.imageUrl = url;
                    BeginInvoke((Action)Persist);
                } catch (Exception ex) { Log.Write("Renovar imagem: " + (ex.InnerException ?? ex).Message); } // tenta de novo na próxima volta
            }
            for (int i = 0; i < 216000 && !quitting; i++) Thread.Sleep(100);
        }
    }
    void Status(string s) { if (s != lastStatus) { lastStatus = s; Log.Write("Estado: " + s); } try { BeginInvoke((Action)(() => status.Text = s)); } catch (Exception) { } }

    void Work() {
        Rpc rpc = null; string accepted = null, loggedKey = ""; Profile last = null; string sent = "", connectedId = ""; long start = 0; var resend = DateTime.MinValue;
        int me = Process.GetCurrentProcess().Id;
        while (!quitting) {
            try {
                var running = new HashSet<string>(); string front = ""; uint fp;
                GetWindowThreadProcessId(GetForegroundWindow(), out fp);
                foreach (var pr in Process.GetProcesses()) using (pr) {
                    var n = pr.ProcessName.ToLowerInvariant(); running.Add(n); if (pr.Id == fp) front = n;
                }
                Profile p; string id;
                lock (gate) { p = cfg.active ? Logic.Pick(cfg.profiles, running, front, last) : null; id = cfg.applicationId; }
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
                        accepted = rpc.SetActivity(me, activity); if (key != loggedKey) { loggedKey = key; Log.Write(rpc.LastLog); }
                        if (activity != null) BeginInvoke((Action<string>)(t => log = t), rpc.LastLog); sent = key; resend = DateTime.UtcNow.AddSeconds(15);
                    }
                    Status("Discord: ligado. " + (!cfg.active ? "Atividade desligada." : p == null ? "Nenhum programa com perfil está aberto." : "A mostrar: " + p.name + (p.imageUrl == "" ? "" : accepted == null ? " (o Discord NÃO confirmou a imagem)" : " (o Discord recebeu a imagem)")));
                }
            } catch (Exception ex) {
                if (ex.Message != lastStatus) Log.Write("Erro na ligação: " + ex);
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
            // se algo falhar, diz o quê em vez de fechar em silêncio
            Log.Start(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "presenca.log"));
            Log.Write("Início: " + DateTime.Now.ToString("yyyy-MM-dd") + ", " + Environment.OSVersion + ", .NET " + Environment.Version);
            AppDomain.CurrentDomain.UnhandledException += (o, e) => { Log.Write("Erro fatal: " + e.ExceptionObject); MessageBox.Show("A Presença teve um erro e vai fechar:\r\n\r\n" + e.ExceptionObject, "Presença"); };
            Application.ThreadException += (o, e) => { Log.Write("Erro na janela: " + e.Exception); MessageBox.Show("Erro: " + e.Exception.Message, "Presença"); };
            Application.EnableVisualStyles();
            Application.Run(new MainForm(args.Contains("--tray")));
        }
    }
}
