using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Web.Script.Serialization;

namespace HandshakeStabilizer
{
    public sealed class UpdateCheckResult
    {
        public bool Success { get; set; }
        public bool UpdateAvailable { get; set; }
        public string LatestTag { get; set; }
        public string ReleaseUrl { get; set; }
        public string ErrorMessage { get; set; }
    }

    public static class UpdateChecker
    {
        public const string CURRENT_VERSION = "3.0.0";
        public const string GITHUB_REPO = "Oakstream-art/Handshake-Stabilizer";
        public const string RELEASES_URL = "https://github.com/Oakstream-art/Handshake-Stabilizer/releases";
        private const string API_LATEST_URL = "https://api.github.com/repos/Oakstream-art/Handshake-Stabilizer/releases/latest";

        public static bool IsNewerVersion(string remoteTag, string currentVersion)
        {
            Version remoteVer = ParseVersionSafe(remoteTag);
            Version currentVer = ParseVersionSafe(currentVersion);
            if (remoteVer == null || currentVer == null) return false;
            return remoteVer > currentVer;
        }

        private static Version ParseVersionSafe(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(1);
            }
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);
            Version v;
            if (Version.TryParse(s, out v))
            {
                return v;
            }
            return null;
        }

        public static UpdateCheckResult CheckForUpdates()
        {
            UpdateCheckResult res = new UpdateCheckResult();
            res.ReleaseUrl = RELEASES_URL;
            res.LatestTag = "v" + CURRENT_VERSION;

            try
            {
                // Enable TLS 1.2 on .NET Framework 4.x
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(API_LATEST_URL);
                req.Method = "GET";
                req.UserAgent = "HandshakeStabilizer/" + CURRENT_VERSION;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream stream = resp.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream))
                {
                    string json = reader.ReadToEnd();
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(json);

                    string tag = dict != null && dict.ContainsKey("tag_name") && dict["tag_name"] != null
                        ? dict["tag_name"].ToString()
                        : ("v" + CURRENT_VERSION);
                    string htmlUrl = dict != null && dict.ContainsKey("html_url") && dict["html_url"] != null
                        ? dict["html_url"].ToString()
                        : RELEASES_URL;

                    res.Success = true;
                    res.LatestTag = tag;
                    res.ReleaseUrl = htmlUrl;
                    res.UpdateAvailable = IsNewerVersion(tag, CURRENT_VERSION);
                    return res;
                }
            }
            catch (WebException wex)
            {
                HttpWebResponse httpResp = wex.Response as HttpWebResponse;
                if (httpResp != null && httpResp.StatusCode == HttpStatusCode.NotFound)
                {
                    // No release published on GitHub yet
                    res.Success = true;
                    res.UpdateAvailable = false;
                    return res;
                }
                res.Success = false;
                res.ErrorMessage = wex.Message;
                return res;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ErrorMessage = ex.Message;
                return res;
            }
        }
    }
}
