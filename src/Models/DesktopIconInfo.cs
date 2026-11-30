using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.Serialization;

namespace DesktopRightAlign.Models
{
    public static class AspectRatioHelper
    {
        public const double MatchTolerance = 0.025;

        public static string NormalizeKey(int width, int height, out double ratioValue)
        {
            if (width <= 0 || height <= 0)
            {
                ratioValue = 16.0 / 9.0;
                return "16:9";
            }

            double r = (double)width / height;
            string[] labels = new[] { "16:9", "16:10", "3:2", "4:3", "5:4", "21:9", "32:9", "1:1", "9:16", "10:16", "2:3", "3:4", "9:21" };
            double[] values = new[] { 16.0 / 9.0, 16.0 / 10.0, 3.0 / 2.0, 4.0 / 3.0, 5.0 / 4.0, 21.0 / 9.0, 32.0 / 9.0, 1.0, 9.0 / 16.0, 10.0 / 16.0, 2.0 / 3.0, 3.0 / 4.0, 9.0 / 21.0 };

            for (int i = 0; i < values.Length; i++)
            {
                if (AreSame(r, values[i]))
                {
                    ratioValue = values[i];
                    return labels[i];
                }
            }

            int g = Gcd(width, height);
            int rw = width / g;
            int rh = height / g;
            ratioValue = r;
            if (rw <= 32 && rh <= 32)
            {
                return string.Format("{0}:{1}", rw, rh);
            }

            if (r >= 32.0)
            {
                return string.Format("{0}:1", Math.Max(1, (int)Math.Round(r)));
            }
            if (r <= 1.0 / 32.0)
            {
                return string.Format("1:{0}", Math.Max(1, (int)Math.Round(1.0 / r)));
            }

            // Approximate arbitrary resolutions to a compact integer A:B ratio (never decimal or slash fraction)
            int bestW = 16;
            int bestH = 9;
            double bestErr = double.MaxValue;
            for (int h = 1; h <= 32; h++)
            {
                int w = (int)Math.Round(h * r);
                if (w < 1 || w > 32) continue;
                double approx = (double)w / h;
                double err = Math.Abs(approx - r) / Math.Max(approx, r);
                if (err + 1e-9 < bestErr)
                {
                    bestErr = err;
                    bestW = w;
                    bestH = h;
                }
            }
            int bg = Gcd(bestW, bestH);
            return string.Format("{0}:{1}", bestW / bg, bestH / bg);
        }

        public static bool TryParseKey(string key, out string normalizedKey, out double ratioValue)
        {
            normalizedKey = null;
            ratioValue = 0;
            if (string.IsNullOrWhiteSpace(key)) return false;

            string s = key.Trim().Replace('×', ':').Replace('x', ':').Replace('X', ':').Replace('/', ':').Replace('：', ':');
            string[] parts = s.Split(new[] { ':' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
            {
                double w, h;
                if (double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out w) &&
                    double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out h) &&
                    w > 0 && h > 0)
                {
                    int iw = (int)Math.Round(w * 100);
                    int ih = (int)Math.Round(h * 100);
                    normalizedKey = NormalizeKey(iw, ih, out ratioValue);
                    return true;
                }
            }
            return false;
        }

        public static bool AreSame(double ratioA, double ratioB)
        {
            if (ratioA <= 0 || ratioB <= 0) return false;
            return Math.Abs(ratioA - ratioB) / Math.Max(ratioA, ratioB) <= MatchTolerance;
        }

        private static int Gcd(int a, int b)
        {
            a = Math.Abs(a);
            b = Math.Abs(b);
            while (b != 0)
            {
                int t = a % b;
                a = b;
                b = t;
            }
            return a == 0 ? 1 : a;
        }
    }
    public class DesktopIconInfo
    {
        public string DisplayName { get; set; }
        public string ParsingName { get; set; }
        public int CurrentX { get; set; }
        public int CurrentY { get; set; }
        public int TargetX { get; set; }
        public int TargetY { get; set; }
        public string ItemType { get; set; }
        public long SizeBytes { get; set; }
        public DateTime? ModifiedTime { get; set; }
        public bool IsSystemIcon { get; set; }
        public bool IsFolder { get; set; }
    }

    [DataContract]
    public class SavedIconPosition
    {
        [DataMember]
        public string ParsingName { get; set; }

        [DataMember]
        public string DisplayName { get; set; }

        [DataMember]
        public int X { get; set; }

        [DataMember]
        public int Y { get; set; }
    }

    [DataContract]
    public class DesktopLayoutBackup
    {
        [DataMember]
        public string SavedAtUtc { get; set; }

        [DataMember]
        public int WorkAreaLeft { get; set; }

        [DataMember]
        public int WorkAreaTop { get; set; }

        [DataMember]
        public int WorkAreaWidth { get; set; }

        [DataMember]
        public int WorkAreaHeight { get; set; }

        [DataMember]
        public uint DpiX { get; set; }

        [DataMember]
        public uint DpiY { get; set; }

        [DataMember]
        public List<SavedIconPosition> Icons { get; set; }

        public DesktopLayoutBackup()
        {
            Icons = new List<SavedIconPosition>();
        }
    }

    public class DesktopEnvironmentInfo
    {
        public int MonitorWidth { get; set; }
        public int MonitorHeight { get; set; }
        public string AspectRatioKey { get; set; }
        public double AspectRatioValue { get; set; }
        public int WorkAreaLeft { get; set; }
        public int WorkAreaTop { get; set; }
        public int WorkAreaWidth { get; set; }
        public int WorkAreaHeight { get; set; }
        public uint DpiX { get; set; }
        public uint DpiY { get; set; }
        public double DpiScaleX { get { return DpiX > 0 ? DpiX / 96.0 : 1.0; } }
        public double DpiScaleY { get { return DpiY > 0 ? DpiY / 96.0 : 1.0; } }
        public int ScalePercent { get { return DpiX > 0 ? (int)Math.Round(DpiX * 100.0 / 96.0) : 100; } }
        public int SpacingX { get; set; }
        public int SpacingY { get; set; }
        public bool NativeAutoArrange { get; set; }
        public bool NativeSnapToGrid { get; set; }
        public int IconCount { get; set; }
        public IntPtr DefViewHwnd { get; set; }
        public IntPtr ListViewHwnd { get; set; }
    }
}
