using System;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace AgyComputerUse
{
    internal static class JsonCodec
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            ser.RecursionLimit = 256;
            return ser;
        }

        public static string Serialize(object obj)
        {
            return CreateSerializer().Serialize(obj);
        }

        public static Dictionary<string, object> DeserializeObject(string json)
        {
            if (string.IsNullOrEmpty(json)) return new Dictionary<string, object>();
            object obj = CreateSerializer().DeserializeObject(json);
            Dictionary<string, object> dict = obj as Dictionary<string, object>;
            if (dict == null) throw new InvalidOperationException("Expected JSON object");
            return dict;
        }

        public static string GetString(Dictionary<string, object> dict, string key, string fallback)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            return Convert.ToString(dict[key]);
        }

        public static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            try { return Convert.ToBoolean(dict[key]); } catch { return fallback; }
        }

        public static int GetInt(Dictionary<string, object> dict, string key, int fallback)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            try { return Convert.ToInt32(dict[key]); } catch { return fallback; }
        }

        public static long GetLong(Dictionary<string, object> dict, string key, long fallback)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            try { return Convert.ToInt64(dict[key]); } catch { return fallback; }
        }

        public static double GetDouble(Dictionary<string, object> dict, string key, double fallback)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            try { return Convert.ToDouble(dict[key]); } catch { return fallback; }
        }

        public static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key)) return null;
            return dict[key] as Dictionary<string, object>;
        }
    }
}
