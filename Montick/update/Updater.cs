using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Collections.Generic;

static class Updater {
    const string Channel = "https://descargas.montick.app/update/ppsspp/";
    const string Title = "Montick Infra";
    const int Limit = 128 * 1024 * 1024;

    static void Copy(Stream input, Stream output, long limit) {
        var buffer = new byte[65536];
        int count;
        while ((count = input.Read(buffer, 0, buffer.Length)) > 0) {
            limit -= count;
            if (limit < 0) throw new InvalidDataException();
            output.Write(buffer, 0, count);
        }
    }
    static void Get(string path, Stream output, int limit) {
        var request = (HttpWebRequest)WebRequest.Create(Channel + path);
        request.AllowAutoRedirect = false;
        request.Timeout = request.ReadWriteTimeout = limit == Limit ? 30000 : 6000;
        using (var response = (HttpWebResponse)request.GetResponse()) {
            if (response.StatusCode != HttpStatusCode.OK) throw new IOException();
            using (var input = response.GetResponseStream()) Copy(input, output, limit);
        }
    }
    internal static int Verify(string manifest, out string hash) {
        string[] lines = manifest.Trim().Split('\n');
        string data = lines[0].TrimEnd('\r');
        if (lines.Length != 2 || !Regex.IsMatch(data, @"\Amontick-ppsspp-v1\|[1-9][0-9]{0,8}\|[a-f0-9]{64}\|[a-f0-9]{64}\z"))
            throw new InvalidDataException();
        using (var rsa = new RSACryptoServiceProvider()) {
            rsa.PersistKeyInCsp = false;
            rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(Build.Modulus), Exponent = new byte[]{1,0,1} });
            if (!rsa.VerifyData(Encoding.ASCII.GetBytes(data), "SHA256", Convert.FromBase64String(lines[1])))
                throw new InvalidDataException();
        }
        string[] fields = data.Split('|');
        hash = fields[2];
        return int.Parse(fields[1]);
    }
    static void CheckPath(string root, string name) {
        foreach (string part in name.Split('/')) {
            if (part.Length == 0 || part == "." || part.EndsWith(".") || part.EndsWith(" ") ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new InvalidDataException();
            root = Path.Combine(root, part);
            if ((Directory.Exists(root) || File.Exists(root)) && (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException();
        }
    }
    internal static void Apply(string root, string temp, string hash) {
        var files = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long remaining = 256L*1024*1024;
        using (var input = File.OpenRead(Path.Combine(temp,"package.zip"))) {
            using (var sha = SHA256.Create()) {
                string digest = BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
                if (digest != hash) throw new InvalidDataException();
            }
            input.Position = 0;
            using (var zip = new ZipArchive(input, ZipArchiveMode.Read)) {
                foreach (var entry in zip.Entries) {
                    string name = entry.FullName;
                    if (name == "memstick/PSP/SYSTEM/ppsspp.ini") continue;
                    if (name != "PPSSPPWindows64.exe" && name != "MontickInfra.dll" && name != "MontickUpdate.exe" &&
                        name != "LICENSE.TXT" && name != "LEEME.txt" && !name.StartsWith("assets/", StringComparison.Ordinal))
                        throw new InvalidDataException();
                    CheckPath(root, name);
                    if (!seen.Add(name) || (remaining -= entry.Length) < 0) throw new InvalidDataException();
                    string staged = Path.Combine(temp, "new", name);
                    Directory.CreateDirectory(Path.GetDirectoryName(staged));
                    using (var src = entry.Open())
                    using (var dst = File.Open(staged, FileMode.CreateNew, FileAccess.Write))
                        Copy(src, dst, entry.Length);
                    files.Add(name);
                }
            }
        }
        if (!seen.Contains("PPSSPPWindows64.exe") || !seen.Contains("MontickInfra.dll") || !seen.Contains("MontickUpdate.exe") || !seen.Contains("assets/compat.ini"))
            throw new InvalidDataException();
        // Install the executable last. Keep rollback copies until the entire set is in place.
        files.Remove("PPSSPPWindows64.exe");
        files.Add("PPSSPPWindows64.exe");
        var changed = new Stack<string>();
        try {
            foreach (var name in files) {
                string dst = Path.Combine(root, name), old = Path.Combine(temp,"old",name);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                if (File.Exists(dst)) {
                    Directory.CreateDirectory(Path.GetDirectoryName(old));
                    File.Move(dst, old);
                }
                changed.Push(name);
                File.Move(Path.Combine(temp,"new",name), dst);
            }
        } catch {
            foreach (var name in changed) {
                string dst = Path.Combine(root,name), old = Path.Combine(temp,"old",name);
                if (File.Exists(dst)) File.Delete(dst);
                if (File.Exists(old)) File.Move(old,dst);
            }
            throw;
        }
    }
    [STAThread]
    static void Main(string[] args) {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        bool notify = args.Length == 0;
        string stage = null;
        using (var gate = new Mutex(false, @"Local\MontickInfraUpdate")) {
            try {
                if (!gate.WaitOne(0)) return;
                Process parent = notify ? null : Process.GetProcessById(int.Parse(args[0]));
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                string hash;
                int revision;
                using (var manifest = new MemoryStream()) {
                    Get("latest.txt?t="+DateTimeOffset.UtcNow.ToUnixTimeSeconds(),manifest,4096);
                    revision = Verify(Encoding.ASCII.GetString(manifest.ToArray()),out hash);
                }
                if (revision <= Build.Revision) {
                    if (notify) MessageBox.Show("Ya tienes la versión más reciente (r"+Build.Revision+").",Title);
                    return;
                }
                if (MessageBox.Show("Montick Infra r"+revision+" disponible. ¿Descargar e instalar al cerrar PPSSPP?\nGuarda tu partida y cierra todas las ventanas del emulador.",Title,MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                notify = true;
                stage = Path.Combine(root,".montick-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stage);
                using (var download = File.Open(Path.Combine(stage,"package.zip"),FileMode.CreateNew,FileAccess.Write))
                    Get(revision+"/windows-x64.zip",download,Limit);
                if (parent != null) parent.WaitForExit();
                foreach (var proc in Process.GetProcessesByName("PPSSPPWindows64")) {
                    if (string.Equals(proc.MainModule.FileName, Path.Combine(root,"PPSSPPWindows64.exe"),StringComparison.OrdinalIgnoreCase))
                        throw new IOException();
                }
                Apply(root,stage,hash);
                MessageBox.Show("Actualización completada. Ya puedes abrir PPSSPP.",Title);
            } catch (Exception e) {
                if (notify) MessageBox.Show("No se pudo completar la actualización. Cierra PPSSPP y vuelve a intentarlo.\n"+e.Message,Title);
                if (stage != null && Directory.Exists(Path.Combine(stage,"old"))) stage = null;
            } finally {
                if (stage != null) {
                    try { Directory.Delete(stage,true); } catch (IOException) {} catch (UnauthorizedAccessException) {}
                }
            }
        }
    }
}
