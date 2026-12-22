using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Web.Script.Serialization;
using Dict = System.Collections.Generic.Dictionary<string, object>;

public class Profile {
    public bool enabled = true, showElapsed = true, always = false, imageLinked = false;
    public string process = "", exePath = "", name = "", details = "", state = "", imageFile = "", imageUrl = "", imageText = "",
        button1 = "", url1 = "", button2 = "", url2 = "";
}
public class Config {
    public int version = 1;
    public string applicationId = "", theme = "auto";
    public bool active = true, closeToTray = true, duplicateGuideShown = false;
    public List<Profile> profiles = new List<Profile>();

    public static Config Load(string path, out string warning) {
        warning = null;
        if (!File.Exists(path)) return new Config();
        try {
            var c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(path, Encoding.UTF8));
            if (c == null || c.profiles == null || c.profiles.Contains(null)) throw new Exception();
            return c;
        } catch (Exception) {
            var copy = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), "config.estragado-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
            File.Copy(path, copy, true);
            warning = "Não consegui ler o config.json. Guardei uma cópia em " + Path.GetFileName(copy) + " e comecei de novo.";
            return new Config();
        }
    }
    public void Save(string path) {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Logic.Indent(new JavaScriptSerializer().Serialize(this)), new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
    }
}

// presenca.log: apagado e recriado em cada arranque.
public static class Log {
    static readonly object gate = new object(); static string path; static long size;
    public static void Start(string file) {
        lock (gate) { path = file; size = 0; try { File.WriteAllText(path, ""); } catch (Exception) { path = null; } }
    }
    public static void Write(string s) {
        lock (gate) {
            if (path == null || size > 2000000) return;
            var line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s + "\r\n";
            try { File.AppendAllText(path, line, Encoding.UTF8); size += line.Length; } catch (Exception) { }
        }
    }
}

public static class Logic {
    // O JavaScriptSerializer escreve tudo numa linha; isto indenta sem mexer no conteúdo dos textos.
    public static string Indent(string json) {
        var o = new StringBuilder(); int depth = 0; bool text = false;
        for (int i = 0; i < json.Length; i++) {
            char c = json[i];
            if (text) {
                o.Append(c);
                if (c == '\\') o.Append(json[++i]); else if (c == '"') text = false;
            }
            else if (c == '"') { o.Append(c); text = true; }
            else if ((c == '{' || c == '[') && i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']')) o.Append(c).Append(json[++i]);
            else if (c == '{' || c == '[') o.Append(c).Append("\r\n").Append(' ', 2 * ++depth);
            else if (c == '}' || c == ']') o.Append("\r\n").Append(' ', 2 * --depth).Append(c);
            else if (c == ',') o.Append(c).Append("\r\n").Append(' ', 2 * depth);
            else if (c == ':') o.Append(": ");
            else o.Append(c);
        }
        return o.Append("\r\n").ToString();
    }
    // Ordem do botão de tema: claro, rosa, escuro.
    public static string NextTheme(string t) { return t == "light" ? "pink" : t == "pink" ? "dark" : "light"; }
    public static bool IsWebUrl(string s) {
        Uri u; return Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http");
    }
    public static bool IsAssetKey(string s) { return System.Text.RegularExpressions.Regex.IsMatch(s, "^[a-z0-9_-]{2,32}$"); }
    // O Discord só vai buscar imagens a links https.
    public static string Https(string s) { return s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "https://" + s.Substring(7) : s; }
    // Os links de anexos do Discord expiram.
    public static bool IsDiscordLink(string s) {
        Uri u; return Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Host == "cdn.discordapp.com" || u.Host == "media.discordapp.net");
    }
    // Um só perfil em uso por programa.
    public static void UseOnly(List<Profile> all, Profile p) {
        if (!p.enabled) return;
        foreach (var o in all) {
            if (o == p) continue;
            if (o.process.ToLowerInvariant() == p.process.ToLowerInvariant()) o.enabled = false;
            if (p.always) o.always = false; // só um perfil "sempre ativo"
        }
    }
    // Texto ao passar o rato: vazio = nome. O Discord exige 2 letras e apara espaços,
    // por isso completa-se com U+3164, um carácter que aparece em branco.
    public static string HoverText(Profile p) {
        if (string.IsNullOrEmpty(p.imageText)) return p.name;
        var t = p.imageText.Trim();
        return t.Length >= 2 ? p.imageText : t.Length == 1 ? t + "\u3164" : "\u3164\u3164";
    }
    public static string Validate(Profile p) {
        if (p.imageText != null && p.imageText.Length > 128) return "O texto ao passar o rato pode ter até 128 letras.";
        if (p.process == "" && !p.always) return "Escolha um programa, ou marque \"Sempre ativa\".";
        if (p.name.Length < 2 || p.name.Length > 128) return "O nome precisa de 2 a 128 letras.";
        foreach (var t in new[] { p.details, p.state })
            if (t.Length == 1 || t.Length > 128) return "Os textos extra ficam vazios ou com 2 a 128 letras.";
        var b = new[] { new[] { p.button1, p.url1 }, new[] { p.button2, p.url2 } };
        foreach (var x in b) {
            if (x[0] == "" && x[1] == "") continue;
            if (x[0] == "" || x[0].Length > 32 || x[1].Length > 512 || !IsWebUrl(x[1])) return "Cada botão precisa de texto (até 32 letras) e de um link https://";
        }
        if (p.imageUrl != "" && !IsAssetKey(p.imageUrl) && (!IsWebUrl(p.imageUrl) || p.imageUrl.Length > 256)) return "Use um link https:// (até 256 letras), um ficheiro, ou o nome de uma imagem carregada no portal.";
        return null;
    }
    // Ganha o programa em primeiro plano; senão o último usado; senão o primeiro aberto;
    // sem nenhum aberto, o perfil "sempre ativo".
    public static Profile Pick(List<Profile> all, ICollection<string> running, string foreground, Profile last) {
        var open = all.Where(p => p.enabled && running.Contains(p.process.ToLowerInvariant())).ToList();
        return open.FirstOrDefault(p => p.process.ToLowerInvariant() == foreground) ?? (open.Contains(last) ? last : open.FirstOrDefault())
            ?? all.FirstOrDefault(p => p.enabled && p.always);
    }
    public static Dict Activity(Profile p, long startMs) {
        var a = new Dict { { "name", p.name }, { "type", 0 } };
        if (p.details != "") a["details"] = p.details;
        if (p.state != "") a["state"] = p.state;
        if (p.showElapsed) a["timestamps"] = new Dict { { "start", startMs } };
        if (p.imageUrl != "") a["assets"] = new Dict { { "large_image", p.imageUrl }, { "large_text", HoverText(p) } };
        var buttons = new List<Dict>();
        if (p.button1 != "") buttons.Add(new Dict { { "label", p.button1 }, { "url", p.url1 } });
        if (p.button2 != "") buttons.Add(new Dict { { "label", p.button2 }, { "url", p.url2 } });
        if (buttons.Count > 0) a["buttons"] = buttons;
        return a;
    }
}

public class Rpc : IDisposable {
    readonly Stream s;
    public Rpc(Stream stream) { s = stream; }
    public static Rpc Connect(string appId) {
        for (int i = 0; i < 10; i++) {
            var pipe = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
            try { pipe.Connect(200); } catch (Exception) { pipe.Dispose(); continue; }
            var r = new Rpc(pipe);
            try { r.Send(0, new Dict { { "v", 1 }, { "client_id", appId } }); r.Receive(); return r; }
            catch (Exception) { r.Dispose(); throw; }
        }
        throw new IOException("O Discord não está aberto. Volto a tentar.");
    }
    public string LastLog = "";
    // Devolve a imagem que o Discord diz ter aceite (null se não a confirmou).
    public string SetActivity(int pid, Dict activity) {
        Send(1, new Dict { { "cmd", "SET_ACTIVITY" }, { "nonce", Guid.NewGuid().ToString() },
            { "args", new Dict { { "pid", pid }, { "activity", activity } } } });
        var reply = Receive();
        LastLog = "Enviado: " + new JavaScriptSerializer().Serialize(activity) + "\r\nResposta: " + new JavaScriptSerializer().Serialize(reply);
        object o; Dict d = reply.TryGetValue("data", out o) ? o as Dict : null;
        d = d != null && d.TryGetValue("assets", out o) ? o as Dict : null;
        return d != null && d.TryGetValue("large_image", out o) ? o as string : null;
    }
    void Send(int op, Dict body) {
        var json = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(body));
        var frame = BitConverter.GetBytes(op).Concat(BitConverter.GetBytes(json.Length)).Concat(json).ToArray();
        s.Write(frame, 0, frame.Length); s.Flush();
    }
    byte[] Read(int n) {
        var b = new byte[n];
        for (int got = 0; got < n; ) {
            var ar = s.BeginRead(b, got, n - got, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(5000)) throw new IOException("O Discord não respondeu.");
            int k = s.EndRead(ar);
            if (k <= 0) throw new IOException("A ligação ao Discord fechou.");
            got += k;
        }
        return b;
    }
    Dict Receive() {
        var head = Read(8);
        int op = BitConverter.ToInt32(head, 0), len = BitConverter.ToInt32(head, 4);
        if (len < 0 || len > 1000000) throw new IOException("Resposta inesperada do Discord.");
        var json = Encoding.UTF8.GetString(Read(len));
        var d = new JavaScriptSerializer().Deserialize<Dict>(json);
        object evt; d.TryGetValue("evt", out evt);
        if (op == 2 || "ERROR".Equals(evt)) {
            var data = d.ContainsKey("data") ? d["data"] as Dict : d;
            throw new InvalidOperationException("O Discord recusou: " + (data != null && data.ContainsKey("message") ? data["message"] : json) + ". Confirme o ID da aplicação.");
        }
        return d;
    }
    public void Dispose() { s.Dispose(); }
}

public static class Images {
    public static string Kind(byte[] b) {
        if (b.Length < 12) return null;
        if (b[0] == 0x89 && b[1] == 0x50) return "png";
        if (b[0] == 0xFF && b[1] == 0xD8) return "jpg";
        if (Encoding.ASCII.GetString(b, 0, 4) == "GIF8") return "gif";
        if (Encoding.ASCII.GetString(b, 0, 4) == "RIFF" && Encoding.ASCII.GetString(b, 8, 4) == "WEBP") return "webp";
        return null;
    }
    // Guarda em assets/ e devolve o caminho relativo à pasta da app.
    public static string Store(string dir, byte[] bytes, string kind) {
        Directory.CreateDirectory(Path.Combine(dir, "assets"));
        var file = Path.Combine("assets", Guid.NewGuid().ToString("N") + "." + kind);
        File.WriteAllBytes(Path.Combine(dir, file), bytes);
        return file;
    }
    public static bool HasCopy(string dir, Profile p) { return p.imageFile != "" && File.Exists(Path.Combine(dir, p.imageFile)); }
    // Links colados que ainda não têm cópia em assets/ (os do Discord expiram e são tratados ao guardar).
    public static bool NeedsCopy(string dir, Profile p) {
        return Logic.IsWebUrl(p.imageUrl) && !Logic.IsDiscordLink(p.imageUrl) && !HasCopy(dir, p);
    }
    static HttpClient Client() {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = 12000000 };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Presenca/1.0");
        return h;
    }
    public static byte[] Download(string url) {
        using (var h = Client()) {
            var bytes = h.GetByteArrayAsync(url).Result;
            if (Kind(bytes) == null) throw new Exception("Esse link não leva diretamente a uma imagem PNG, JPG, GIF ou WebP.");
            return bytes;
        }
    }
    // true só quando o alojamento diz que o ficheiro já não existe (falha de rede não conta).
    public static bool Gone(string url) {
        try {
            using (var h = Client()) using (var r = h.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).Result)
                return r.StatusCode == HttpStatusCode.NotFound || r.StatusCode == HttpStatusCode.Gone;
        } catch (Exception) { return false; }
    }
    // Cabeçalhos escritos à mão: o .NET acrescenta "filename*" e aspas que alguns servidores não entendem.
    public static MultipartFormDataContent Form(byte[] bytes, string kind) {
        var boundary = "presenca" + Guid.NewGuid().ToString("N");
        var form = new MultipartFormDataContent(boundary);
        form.Headers.Remove("Content-Type");
        form.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=" + boundary);
        var part = new ByteArrayContent(bytes);
        part.Headers.TryAddWithoutValidation("Content-Disposition", "form-data; name=\"file\"; filename=\"imagem." + kind + "\"");
        part.Headers.TryAddWithoutValidation("Content-Type", "image/" + (kind == "jpg" ? "jpeg" : kind));
        form.Add(part);
        return form;
    }
    public static string Upload(byte[] bytes, string kind) {
        try { return UploadTo("https://x0.at/", bytes, kind, Form(bytes, kind)); }
        catch (Exception first) {
            Log.Write("x0.at falhou: " + (first.InnerException ?? first).Message);
            var form = new MultipartFormDataContent();
            form.Add(new StringContent("fileupload"), "\"reqtype\"");
            form.Add(new ByteArrayContent(bytes), "\"fileToUpload\"", "\"imagem." + kind + "\"");
            try { return UploadTo("https://catbox.moe/user/api.php", bytes, kind, form); }
            catch (Exception second) {
                Log.Write("Catbox falhou: " + (second.InnerException ?? second).Message);
                throw new Exception("Nem o x0.at nem o Catbox aceitaram a imagem. Tente mais tarde ou cole um link.");
            }
        }
    }
    static string UploadTo(string host, byte[] bytes, string kind, MultipartFormDataContent form) {
        string url; var clock = Stopwatch.StartNew();
        using (var h = Client()) using (form) {
            var r = h.PostAsync(host, form).Result;
            url = r.Content.ReadAsStringAsync().Result.Trim();
            Log.Write("Envio para " + host + ": código " + (int)r.StatusCode + ", " + bytes.Length + " bytes, " + clock.ElapsedMilliseconds + " ms, resposta: " + (url.Length > 200 ? url.Substring(0, 200) : url));
            if (!r.IsSuccessStatusCode || !url.StartsWith("http")) throw new Exception("código " + (int)r.StatusCode);
        }
        url = Logic.Https(url);
        if (Download(url).Length != bytes.Length) throw new Exception("a imagem não ficou completa");
        return url;
    }
}
