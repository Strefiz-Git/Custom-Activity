using System; using System.IO; using System.Linq; using System.Text; using System.Collections.Generic;
class Fake : Stream { // Discord simulado
    public MemoryStream reply = new MemoryStream(), sent = new MemoryStream();
    public void Add(int op, string j) { var b = Encoding.UTF8.GetBytes(j); var p = reply.Position; reply.Seek(0, SeekOrigin.End); var w = new BinaryWriter(reply); w.Write(op); w.Write(b.Length); w.Write(b); reply.Position = p; }
    public override int Read(byte[] b, int o, int c) { return reply.Read(b, o, Math.Min(c, 3)); }
    public override void Write(byte[] b, int o, int c) { sent.Write(b, o, c); }
    public override bool CanRead { get { return true; } } public override bool CanWrite { get { return true; } } public override bool CanSeek { get { return false; } }
    public override long Length { get { return 0; } } public override long Position { get; set; } public override void Flush() { }
    public override long Seek(long a, SeekOrigin b) { return 0; } public override void SetLength(long v) { }
}
class T {
    static int fail; static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FALHA ") + n); if (!c) fail++; }
    static bool Throws(Action a) { try { a(); return false; } catch (Exception) { return true; } }
    static int Main() {
        string w; Directory.CreateDirectory("t"); var f = "t/config.json"; File.Delete(f);
        var c = Config.Load(f, out w); c.profiles.Add(new Profile { process = "CLIPStudioPaint", name = "Clip Studio Paint" }); c.Save(f); c.Save(f);
        Ok(Config.Load(f, out w).profiles[0].name == "Clip Studio Paint" && w == null, "guardar e ler");
        File.WriteAllText(f, "{estragado"); Config.Load(f, out w); Ok(w != null && Directory.GetFiles("t", "config.estragado-*").Length > 0, "json estragado: cópia e aviso");
        var a = c.profiles[0]; var b = new Profile { process = "krita", name = "Krita" };
        var l = new List<Profile> { a, b }; var run = new[] { "clipstudiopaint", "krita" };
        Ok(Logic.Pick(l, run, "krita", a) == b, "primeiro plano ganha"); Ok(Logic.Pick(l, run, "x", b) == b, "senão o último usado");
        Ok(Logic.Pick(l, new string[0], "", a) == null, "programa fechado: sem atividade");
        Ok(Logic.Validate(a) == null, "perfil válido"); a.imageUrl = "www.x.pt/a.gif"; Ok(Logic.Validate(a) != null, "link inválido rejeitado"); a.imageUrl = "https://x.pt/a.gif";
        a.button1 = "Ver"; Ok(Logic.Validate(a) != null, "botão sem link rejeitado"); a.url1 = "https://x.pt";
        var act = Logic.Activity(a, 5); Ok((string)act["name"] == a.name && act.ContainsKey("assets") && act.ContainsKey("buttons") && !act.ContainsKey("details"), "atividade");
        Ok(Images.Kind(Encoding.ASCII.GetBytes("GIF89a......")) == "gif" && Images.Kind(new byte[20]) == null, "formatos");
        var d = new Fake(); d.Add(1, "{\"evt\":null}"); var r = new Rpc(d); r.SetActivity(1, act);
        var s = d.sent.ToArray(); Ok(BitConverter.ToInt32(s, 0) == 1 && BitConverter.ToInt32(s, 4) == s.Length - 8, "formato IPC, leitura parcial");
        d = new Fake(); d.Add(2, "{\"code\":4000,\"message\":\"Invalid Client ID\"}"); Ok(Throws(() => new Rpc(d).SetActivity(1, null)), "erro do Discord");
        Ok(Throws(() => new Rpc(new Fake()).SetActivity(1, null)), "Discord fechou a ligação");
        Ok(Throws(() => Rpc.Connect("1")), "Discord não aberto");
        var u = new List<Profile> { new Profile { process = "a" }, new Profile { process = "a" } }; Logic.UseOnly(u, u[1]); Ok(!u[0].enabled && u[1].enabled, "um perfil por programa");
        d = new Fake(); d.Add(1, "{\"data\":{\"assets\":{\"large_image\":\"mp:x\"}}}"); Ok(new Rpc(d).SetActivity(1, act) == "mp:x", "imagem na resposta");
        Ok(Logic.Https("http://x.pt/a.gif") == "https://x.pt/a.gif", "http passa a https");
        Ok(Logic.IsDiscordLink("https://cdn.discordapp.com/attachments/1/2/a.gif?ex=1&") && !Logic.IsDiscordLink("https://files.catbox.moe/a.gif"), "links do Discord");
        var h = new Profile { name = "Nome" }; Ok(Logic.HoverText(h) == "Nome", "rato: vazio usa o nome");
        h.imageText = " "; Ok(Logic.HoverText(h) == "\u3164\u3164", "rato: espaço fica em branco");
        h.imageText = "a"; Ok(Logic.HoverText(h) == "a\u3164", "rato: 1 letra");
        h.imageText = "Olá"; Ok(Logic.HoverText(h) == "Olá", "rato: texto próprio");
        var mp = Images.Form(new byte[] { 65 }, "gif").ReadAsStringAsync().Result;
        Ok(mp.Contains("name=\"file\"; filename=\"imagem.gif\"") && !mp.Contains("filename*"), "formato do envio");
        Ok(Logic.NextTheme("light") == "pink" && Logic.NextTheme("pink") == "dark" && Logic.NextTheme("dark") == "light", "ordem dos temas");
        var s1 = new Profile { process = "a", always = true }; var s2 = new Profile { process = "b" };
        var sl = new List<Profile> { s1, s2 };
        Ok(Logic.Pick(sl, new string[0], "", null) == s1, "sempre ativa sem programa aberto");
        Ok(Logic.Pick(sl, new[] { "b" }, "x", s1) == s2, "programa aberto ganha à sempre ativa");
        s1.enabled = false; Ok(Logic.Pick(sl, new string[0], "", null) == null, "sempre ativa mas não usada"); s1.enabled = true;
        s2.always = true; Logic.UseOnly(sl, s2); Ok(!s1.always && s1.enabled && s2.always, "só uma sempre ativa");
        var cf = new Config(); cf.profiles.Add(new Profile { process = "p", name = "a \"b\" {c}, [d]: \\", always = true });
        File.Delete(f); cf.Save(f); var js = File.ReadAllText(f);
        Ok(js.Contains("\n      \"name\": ") && Config.Load(f, out w).profiles[0].name == cf.profiles[0].name && w == null, "config indentado");
        Ok(Logic.Indent("{\"a\":[],\"b\":{}}") == "{\r\n  \"a\": [],\r\n  \"b\": {}\r\n}\r\n", "listas vazias");
        var gif = Encoding.ASCII.GetBytes("GIF89a......"); var gp = new Profile { imageUrl = "https://x.pt/a.gif" };
        Ok(Images.NeedsCopy("t", gp), "link sem cópia");
        gp.imageFile = Images.Store("t", gif, "gif");
        Ok(gp.imageFile.EndsWith(".gif") && File.ReadAllBytes(Path.Combine("t", gp.imageFile)).SequenceEqual(gif) && !Images.NeedsCopy("t", gp), "GIF guardado em assets");
        var np = new Profile { name = "Livre", always = true };
        Ok(Logic.Validate(np) == null && Logic.Pick(new List<Profile> { np }, new string[0], "", null) == np, "sem programa: válido e ativo");
        np.always = false; Ok(Logic.Validate(np) != null, "sem programa e sem sempre ativa: rejeitado");
        return fail;
    }
}
