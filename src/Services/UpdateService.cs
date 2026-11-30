using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace DesktopRightAlign.Services
{
    [DataContract]
    internal class GitHubReleaseDto
    {
        [DataMember(Name = "tag_name")]
        public string TagName { get; set; }

        [DataMember(Name = "name")]
        public string Name { get; set; }

        [DataMember(Name = "html_url")]
        public string HtmlUrl { get; set; }

        [DataMember(Name = "body")]
        public string Body { get; set; }

        [DataMember(Name = "assets")]
        public List<GitHubAssetDto> Assets { get; set; }
    }

    [DataContract]
    internal class GitHubAssetDto
    {
        [DataMember(Name = "name")]
        public string Name { get; set; }

        [DataMember(Name = "browser_download_url")]
        public string DownloadUrl { get; set; }

        [DataMember(Name = "size")]
        public long Size { get; set; }
    }

    public class UpdateCheckResult
    {
        public bool Success { get; set; }
        public bool HasUpdate { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string ReleasePageUrl { get; set; }
        public string ReleaseNotes { get; set; }
        public string DownloadUrl { get; set; }
        public string AssetFileName { get; set; }
        public bool IsInstalledEdition { get; set; }
        public string ErrorMessage { get; set; }
    }

    public static class UpdateService
    {
        private const string LatestReleaseApiUrl = "https://api.github.com/repos/IceboundNaNa/windows-desktop-enhance/releases/latest";
        private const string ReleasesPageUrl = "https://github.com/IceboundNaNa/windows-desktop-enhance/releases";

        static UpdateService()
        {
            try
            {
                // Enable TLS 1.2 (3072) and TLS 1.1 (768) on .NET 4.0 target running under .NET 4.5+/4.8
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
            }
            catch
            {
            }
        }

        public static Version GetCurrentVersion()
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            return v ?? new Version(1, 0, 0, 0);
        }

        public static string GetCurrentVersionDisplay()
        {
            Version v = GetCurrentVersion();
            return v.Build > 0 || v.Revision > 0
                ? string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build)
                : string.Format("{0}.{1}.0", v.Major, v.Minor);
        }

        public static bool IsInstalledEdition()
        {
            try
            {
                string currentDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
                if (File.Exists(Path.Combine(currentDir, "Uninstall.exe")))
                {
                    return true;
                }

                using (RegistryKey uKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\WindowsDesktopEnhance", false))
                {
                    if (uKey != null)
                    {
                        object loc = uKey.GetValue("InstallLocation");
                        if (loc != null && string.Equals(loc.ToString().TrimEnd('\\'), currentDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static void CheckForUpdateAsync(Action<UpdateCheckResult> callback)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateCheckResult res = CheckForUpdateSync();
                if (callback != null)
                {
                    callback(res);
                }
            });
        }

        public static UpdateCheckResult CheckForUpdateSync()
        {
            Version currentVer = GetCurrentVersion();
            string currentDisplay = GetCurrentVersionDisplay();
            bool isInstalled = IsInstalledEdition();

            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleaseApiUrl);
                req.Method = "GET";
                req.UserAgent = "Windows-Desktop-Enhance/" + currentDisplay;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 15000;
                req.ReadWriteTimeout = 15000;

                string json;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream stream = resp.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    json = reader.ReadToEnd();
                }

                GitHubReleaseDto dto;
                using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(GitHubReleaseDto));
                    dto = serializer.ReadObject(ms) as GitHubReleaseDto;
                }

                if (dto == null || string.IsNullOrEmpty(dto.TagName))
                {
                    return new UpdateCheckResult
                    {
                        Success = false,
                        CurrentVersion = currentDisplay,
                        IsInstalledEdition = isInstalled,
                        ReleasePageUrl = ReleasesPageUrl,
                        ErrorMessage = "Invalid GitHub release metadata."
                    };
                }

                Version latestVer = ParseVersion(dto.TagName);
                bool hasUpdate = latestVer != null && Normalize4(latestVer) > Normalize4(currentVer);

                string downloadUrl = null;
                string assetName = null;
                if (dto.Assets != null)
                {
                    for (int i = 0; i < dto.Assets.Count; i++)
                    {
                        GitHubAssetDto asset = dto.Assets[i];
                        if (asset == null || string.IsNullOrEmpty(asset.Name) || string.IsNullOrEmpty(asset.DownloadUrl)) continue;
                        if (!asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

                        bool isSetupAsset = asset.Name.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isInstalled && isSetupAsset)
                        {
                            downloadUrl = asset.DownloadUrl;
                            assetName = asset.Name;
                            break;
                        }
                        if (!isInstalled && !isSetupAsset)
                        {
                            downloadUrl = asset.DownloadUrl;
                            assetName = asset.Name;
                            break;
                        }
                    }

                    // Fallback if only one exe asset exists
                    if (string.IsNullOrEmpty(downloadUrl))
                    {
                        for (int i = 0; i < dto.Assets.Count; i++)
                        {
                            GitHubAssetDto asset = dto.Assets[i];
                            if (asset != null && !string.IsNullOrEmpty(asset.Name) && asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            {
                                downloadUrl = asset.DownloadUrl;
                                assetName = asset.Name;
                                break;
                            }
                        }
                    }
                }

                return new UpdateCheckResult
                {
                    Success = true,
                    HasUpdate = hasUpdate,
                    CurrentVersion = currentDisplay,
                    LatestVersion = dto.TagName.TrimStart('v', 'V'),
                    ReleasePageUrl = string.IsNullOrEmpty(dto.HtmlUrl) ? ReleasesPageUrl : dto.HtmlUrl,
                    ReleaseNotes = dto.Body ?? string.Empty,
                    DownloadUrl = downloadUrl,
                    AssetFileName = assetName,
                    IsInstalledEdition = isInstalled
                };
            }
            catch (Exception ex)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    CurrentVersion = currentDisplay,
                    IsInstalledEdition = isInstalled,
                    ReleasePageUrl = ReleasesPageUrl,
                    ErrorMessage = ex.Message
                };
            }
        }

        public static void DownloadAndApplyUpdateAsync(
            UpdateCheckResult updateInfo,
            Action<int> progressCallback,
            Action<string> errorCallback,
            Action beforeExitCallback)
        {
            if (updateInfo == null || string.IsNullOrEmpty(updateInfo.DownloadUrl))
            {
                if (errorCallback != null) errorCallback("No downloadable executable asset found in release.");
                return;
            }

            try
            {
                string tempDir = Path.Combine(Path.GetTempPath(), "WDE_Update");
                Directory.CreateDirectory(tempDir);
                string fileName = string.IsNullOrEmpty(updateInfo.AssetFileName)
                    ? (updateInfo.IsInstalledEdition ? "Windows.Desktop.Enhance.Setup.exe" : "Windows.Desktop.Enhance.exe")
                    : updateInfo.AssetFileName;
                string downloadedPath = Path.Combine(tempDir, fileName);
                if (File.Exists(downloadedPath))
                {
                    try { File.Delete(downloadedPath); } catch { }
                }

                WebClient client = new WebClient();
                client.Headers.Add("User-Agent", "Windows-Desktop-Enhance/" + updateInfo.CurrentVersion);
                client.DownloadProgressChanged += delegate(object sender, DownloadProgressChangedEventArgs e)
                {
                    if (progressCallback != null) progressCallback(e.ProgressPercentage);
                };
                client.DownloadFileCompleted += delegate(object sender, System.ComponentModel.AsyncCompletedEventArgs e)
                {
                    try
                    {
                        client.Dispose();
                        if (e.Error != null)
                        {
                            if (errorCallback != null) errorCallback(e.Error.Message);
                            return;
                        }
                        if (e.Cancelled)
                        {
                            if (errorCallback != null) errorCallback("Download cancelled.");
                            return;
                        }

                        if (!IsValidExecutable(downloadedPath))
                        {
                            if (errorCallback != null) errorCallback("Downloaded file is not a valid Windows executable.");
                            return;
                        }

                        ApplyDownloadedUpdate(downloadedPath, updateInfo.IsInstalledEdition, beforeExitCallback, errorCallback);
                    }
                    catch (Exception ex)
                    {
                        if (errorCallback != null) errorCallback(ex.Message);
                    }
                };

                client.DownloadFileAsync(new Uri(updateInfo.DownloadUrl), downloadedPath);
            }
            catch (Exception ex)
            {
                if (errorCallback != null) errorCallback(ex.Message);
            }
        }

        private static bool IsValidExecutable(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists || fi.Length < 65536) return false;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read))
                {
                    int b0 = fs.ReadByte();
                    int b1 = fs.ReadByte();
                    return b0 == 'M' && b1 == 'Z';
                }
            }
            catch
            {
                return false;
            }
        }

        private static void ApplyDownloadedUpdate(
            string downloadedPath,
            bool isInstalled,
            Action beforeExitCallback,
            Action<string> errorCallback)
        {
            string currentExe = Assembly.GetExecutingAssembly().Location;
            string currentDir = Path.GetDirectoryName(currentExe) ?? string.Empty;

            if (isInstalled)
            {
                // Run the downloaded installer in silent --update mode targeting currentDir
                ProcessStartInfo psi = new ProcessStartInfo(
                    downloadedPath,
                    string.Format("--update \"{0}\"", currentDir));
                psi.UseShellExecute = true;
                if (beforeExitCallback != null) beforeExitCallback();
                Process.Start(psi);
                return;
            }

            // Portable self-replace script: wait for current PID to exit, overwrite currentExe, clean up, and relaunch
            int pid = Process.GetCurrentProcess().Id;
            string scriptPath = Path.Combine(Path.GetDirectoryName(downloadedPath) ?? Path.GetTempPath(), "apply_update.ps1");
            string script = string.Format(
                "$ErrorActionPreference = 'Stop'\r\n" +
                "for ($i = 0; $i -lt 40; $i++) {{\r\n" +
                "  if (-not (Get-Process -Id {0} -ErrorAction SilentlyContinue)) {{ break }}\r\n" +
                "  Start-Sleep -Milliseconds 250\r\n" +
                "}}\r\n" +
                "Copy-Item -LiteralPath '{1}' -Destination '{2}' -Force\r\n" +
                "Start-Process -FilePath '{2}'\r\n" +
                "Remove-Item -LiteralPath '{1}' -Force -ErrorAction SilentlyContinue\r\n",
                pid,
                downloadedPath.Replace("'", "''"),
                currentExe.Replace("'", "''"));

            File.WriteAllText(scriptPath, script, Encoding.UTF8);

            ProcessStartInfo ps = new ProcessStartInfo(
                "powershell.exe",
                string.Format("-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{0}\"", scriptPath));
            ps.CreateNoWindow = true;
            ps.UseShellExecute = false;

            if (beforeExitCallback != null) beforeExitCallback();
            Process.Start(ps);
        }

        private static Version ParseVersion(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            string clean = tag.Trim().TrimStart('v', 'V');
            int dash = clean.IndexOf('-');
            if (dash > 0) clean = clean.Substring(0, dash);
            Version v;
            if (Version.TryParse(clean, out v)) return v;
            return null;
        }

        private static Version Normalize4(Version v)
        {
            return new Version(
                Math.Max(0, v.Major),
                Math.Max(0, v.Minor),
                Math.Max(0, v.Build),
                Math.Max(0, v.Revision));
        }
    }
}
