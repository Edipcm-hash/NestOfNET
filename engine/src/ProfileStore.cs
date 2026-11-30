using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NestOfNET.Engine
{
    internal sealed class ProfileEntry
    {
        public string Id = "";
        public string Name = "";
        public ScopeConfig Scope = new ScopeConfig();
        public List<string> Ssids = new List<string>();
        public string Start = "";
        public string End = "";

        public JsonObject ToJson()
        {
            var json = new JsonObject();
            json["id"] = Id;
            json["name"] = Name;
            json["scope"] = Scope.ToJson();
            json["ssids"] = Util.ToObjectArray(Ssids);
            json["start"] = Start;
            json["end"] = End;
            return json;
        }

        public static ProfileEntry FromJson(JsonObject json)
        {
            if (json == null) return null;
            var entry = new ProfileEntry();
            entry.Id = json.GetString("id", "");
            entry.Name = json.GetString("name", "Profil");
            entry.Scope = ScopeConfig.FromJson(json.GetObject("scope"));
            if (entry.Scope == null) entry.Scope = ScopeConfig.Default();
            entry.Ssids = json.GetStrings("ssids");
            entry.Start = json.GetString("start", "");
            entry.End = json.GetString("end", "");
            if (string.IsNullOrEmpty(entry.Id)) return null;
            entry.Scope.Validate();
            return entry;
        }
    }

    internal sealed class ProfileBook
    {
        public string Active = "default";
        public List<ProfileEntry> Profiles = new List<ProfileEntry>();

        public static ProfileBook Load(ScopeConfig current)
        {
            ProfileBook book = null;
            try
            {
                JsonObject json = Json.ReadFile(Paths.ProfilesPath);
                if (json != null)
                {
                    book = new ProfileBook();
                    book.Active = json.GetString("active", "default");
                    foreach (object item in json.GetArray("profiles"))
                    {
                        ProfileEntry entry = ProfileEntry.FromJson(item as JsonObject);
                        if (entry != null) book.Profiles.Add(entry);
                    }
                }
            }
            catch { }
            if (book == null || book.Profiles.Count == 0)
            {
                book = new ProfileBook();
                book.Profiles.Add(new ProfileEntry { Id = "default", Name = "Varsayılan", Scope = current });
            }
            if (book.Find(book.Active) == null) book.Active = book.Profiles[0].Id;
            return book;
        }

        public ProfileEntry Find(string id)
        {
            return Profiles.Find(delegate(ProfileEntry p) { return string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase); });
        }

        public ProfileEntry ActiveEntry { get { return Find(Active); } }

        public void Save()
        {
            var json = new JsonObject();
            json["version"] = 1;
            json["active"] = Active;
            var list = new List<object>();
            foreach (ProfileEntry entry in Profiles) list.Add(entry.ToJson());
            json["profiles"] = list;
            Json.WriteFile(Paths.ProfilesPath, json);
        }

        public JsonObject ToJson()
        {
            var json = new JsonObject();
            json["active"] = Active;
            var list = new List<object>();
            foreach (ProfileEntry entry in Profiles)
            {
                var row = new JsonObject();
                row["id"] = entry.Id;
                row["name"] = entry.Name;
                row["ssids"] = Util.ToObjectArray(entry.Ssids);
                row["start"] = entry.Start;
                row["end"] = entry.End;
                row["scope"] = entry.Scope.ToJson();
                row["summary"] = entry.Scope.Profiles.Count + " profil · " +
                                 (entry.Scope.AllApps ? "tüm uygulamalar" : "seçili uygulamalar");
                list.Add(row);
            }
            json["profiles"] = list;
            json["ssid"] = NetworkInfo.Ssid();
            return json;
        }

        public string Match(string ssid)
        {
            string now = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
            foreach (ProfileEntry entry in Profiles)
            {
                if (entry.Id == Active) continue;
                bool ssidMatch = false;
                foreach (string candidate in entry.Ssids)
                {
                    if (string.Equals(candidate, ssid, StringComparison.OrdinalIgnoreCase))
                    {
                        ssidMatch = true;
                        break;
                    }
                }
                if (!ssidMatch) continue;
                if (!InWindow(now, entry.Start, entry.End)) continue;
                return entry.Id;
            }
            return "";
        }

        private static bool InWindow(string now, string start, string end)
        {
            if (string.IsNullOrEmpty(start) || string.IsNullOrEmpty(end)) return true;
            return string.CompareOrdinal(now, start) >= 0 && string.CompareOrdinal(now, end) <= 0;
        }
    }

    internal static class NetworkInfo
    {
        private static string _ssid = "";
        private static DateTime _ssidAt = DateTime.MinValue;

        public static string Ssid()
        {
            if ((DateTime.Now - _ssidAt).TotalSeconds < 20) return _ssid;
            _ssidAt = DateTime.Now;
            try
            {
                ProcessResult result = Shell.Run("netsh", "wlan show interfaces", 5000);
                Match match = Regex.Match(result.StdOut, @"^\s*SSID\s*:\s*(.+?)\s*$",
                    RegexOptions.Multiline | RegexOptions.IgnoreCase);
                _ssid = match.Success ? match.Groups[1].Value.Trim() : "";
            }
            catch { _ssid = ""; }
            return _ssid;
        }
    }
}
