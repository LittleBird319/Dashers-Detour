// Dasher's Detour - checking for and installing updates, the same way Bark Park does it.
// An update is installed only when the player says so, and only if it matches its published fingerprint.

using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace DashersDetour
{
    [DataContract]
    public class UpdateInfo
    {
        [DataMember] public string Version;
        [DataMember] public string InstallerUrl;
        [DataMember] public string Sha256;
    }

    public static class Updater
    {
        public const string Version = "1.2";
        const string Feed = "https://github.com/LittleBird319/Dashers-Detour/releases/latest/download/update.json";
        const string Releases = "https://github.com/LittleBird319/Dashers-Detour/releases/download/";

        static HttpClient Client()
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;   // GitHub needs it
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "DashersDetour/" + Version);
            return c;
        }

        public static bool IsNewer(string offered, string current)
        {
            System.Version a, b;
            return System.Version.TryParse(offered, out a) && System.Version.TryParse(current, out b) && a > b;
        }

        /// <summary>The newest release, or null if there are none yet.</summary>
        public static async Task<UpdateInfo> Check()
        {
            using (var c = Client())
            using (var reply = await c.GetAsync(Feed))
            {
                if ((int)reply.StatusCode == 404) return null;
                reply.EnsureSuccessStatusCode();
                using (var m = new MemoryStream(await reply.Content.ReadAsByteArrayAsync()))
                    return (UpdateInfo)new DataContractJsonSerializer(typeof(UpdateInfo)).ReadObject(m);
            }
        }

        /// <summary>Downloads the installer, checks it, and starts it. It waits for the game to close.</summary>
        public static async Task Install(UpdateInfo info)
        {
            const string wrong = "The update didn't match what was published, so it wasn't installed.";
            if (info.InstallerUrl == null || !info.InstallerUrl.StartsWith(Releases, StringComparison.Ordinal))
                throw new InvalidOperationException(wrong);
            byte[] bytes;
            using (var c = Client()) bytes = await c.GetByteArrayAsync(info.InstallerUrl);
            var print = new StringBuilder();
            using (var sha = SHA256.Create())
                foreach (var b in sha.ComputeHash(bytes)) print.Append(b.ToString("x2"));
            if (!string.Equals(print.ToString(), info.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(wrong);
            var folder = Path.Combine(Path.GetTempPath(), "Dasher's Detour update");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "Dashers Detour Setup.exe");
            File.WriteAllBytes(file, bytes);
            Process.Start(new ProcessStartInfo(file, "/S /UPDATE") { UseShellExecute = true });
        }
    }
}
