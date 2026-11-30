using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace DesktopRightAlign.Models
{
    [DataContract]
    public class ExclusionZone
    {
        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public int Left { get; set; }

        [DataMember]
        public int Top { get; set; }

        [DataMember]
        public int Width { get; set; }

        [DataMember]
        public int Height { get; set; }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public int ReferenceWorkLeft { get; set; }

        [DataMember]
        public int ReferenceWorkTop { get; set; }

        [DataMember]
        public int ReferenceWorkWidth { get; set; }

        [DataMember]
        public int ReferenceWorkHeight { get; set; }

        [DataMember]
        public string AspectRatioKey { get; set; }

        [DataMember]
        public double AspectRatioValue { get; set; }

        [DataMember]
        public int ReferenceMonitorWidth { get; set; }

        [DataMember]
        public int ReferenceMonitorHeight { get; set; }

        [DataMember]
        public double NormLeft { get; set; }

        [DataMember]
        public double NormTop { get; set; }

        [DataMember]
        public double NormWidth { get; set; }

        [DataMember]
        public double NormHeight { get; set; }

        public int Right { get { return Left + Width; } }
        public int Bottom { get { return Top + Height; } }

        public ExclusionZone()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "避让区域";
            Enabled = true;
        }

        public bool HasValidGeometry()
        {
            return (Width > 0 && Height > 0) || (NormWidth > 0 && NormHeight > 0);
        }

        public void SyncNormalizedFromPixels()
        {
            if (ReferenceWorkWidth > 0 && ReferenceWorkHeight > 0 && Width > 0 && Height > 0)
            {
                NormLeft = Math.Max(0.0, Math.Min(1.0, (double)(Left - ReferenceWorkLeft) / ReferenceWorkWidth));
                NormTop = Math.Max(0.0, Math.Min(1.0, (double)(Top - ReferenceWorkTop) / ReferenceWorkHeight));
                NormWidth = Math.Max(0.01, Math.Min(1.0, (double)Width / ReferenceWorkWidth));
                NormHeight = Math.Max(0.01, Math.Min(1.0, (double)Height / ReferenceWorkHeight));
            }
        }

        public bool MatchesEnvironment(DesktopEnvironmentInfo env)
        {
            if (env == null) return true;
            if (AspectRatioValue > 0 && env.AspectRatioValue > 0)
            {
                return AspectRatioHelper.AreSame(AspectRatioValue, env.AspectRatioValue);
            }
            if (!string.IsNullOrEmpty(AspectRatioKey) && !string.IsNullOrEmpty(env.AspectRatioKey))
            {
                return string.Equals(AspectRatioKey, env.AspectRatioKey, StringComparison.OrdinalIgnoreCase);
            }
            if (ReferenceWorkWidth > 0 && ReferenceWorkHeight > 0 && env.WorkAreaWidth > 0 && env.WorkAreaHeight > 0)
            {
                double refRatio = (double)ReferenceWorkWidth / ReferenceWorkHeight;
                double curRatio = (double)env.WorkAreaWidth / env.WorkAreaHeight;
                return Math.Abs(refRatio - curRatio) / Math.Max(refRatio, curRatio) <= 0.05;
            }
            return true;
        }

        public void GetAdaptedBounds(DesktopEnvironmentInfo env, bool adaptiveScaling, out int outLeft, out int outTop, out int outRight, out int outBottom)
        {
            if (env != null && env.WorkAreaWidth > 0 && env.WorkAreaHeight > 0)
            {
                // Exact pixel match when same work area dimensions & origin
                if (Width > 0 && Height > 0 &&
                    ReferenceWorkWidth == env.WorkAreaWidth && ReferenceWorkHeight == env.WorkAreaHeight &&
                    ReferenceWorkLeft == env.WorkAreaLeft && ReferenceWorkTop == env.WorkAreaTop)
                {
                    outLeft = Left;
                    outTop = Top;
                    outRight = Left + Width;
                    outBottom = Top + Height;
                    return;
                }

                // Proportional mapping across any resolutions sharing the aspect ratio
                if (NormWidth > 0 && NormHeight > 0)
                {
                    outLeft = env.WorkAreaLeft + (int)Math.Round(NormLeft * env.WorkAreaWidth);
                    outTop = env.WorkAreaTop + (int)Math.Round(NormTop * env.WorkAreaHeight);
                    int w = Math.Max(16, (int)Math.Round(NormWidth * env.WorkAreaWidth));
                    int h = Math.Max(16, (int)Math.Round(NormHeight * env.WorkAreaHeight));
                    outRight = outLeft + w;
                    outBottom = outTop + h;
                    return;
                }

                if (Width > 0 && Height > 0 && ReferenceWorkWidth > 0 && ReferenceWorkHeight > 0)
                {
                    double sx = (double)env.WorkAreaWidth / ReferenceWorkWidth;
                    double sy = (double)env.WorkAreaHeight / ReferenceWorkHeight;
                    outLeft = env.WorkAreaLeft + (int)Math.Round((Left - ReferenceWorkLeft) * sx);
                    outTop = env.WorkAreaTop + (int)Math.Round((Top - ReferenceWorkTop) * sy);
                    int w = Math.Max(16, (int)Math.Round(Width * sx));
                    int h = Math.Max(16, (int)Math.Round(Height * sy));
                    outRight = outLeft + w;
                    outBottom = outTop + h;
                    return;
                }
            }

            outLeft = Left;
            outTop = Top;
            outRight = Left + Width;
            outBottom = Top + Height;
        }

        public bool Intersects(int rectLeft, int rectTop, int rectRight, int rectBottom)
        {
            if (!Enabled || Width <= 0 || Height <= 0) return false;
            return rectLeft < Right && rectRight > Left && rectTop < Bottom && rectBottom > Top;
        }

        public bool Intersects(int rectLeft, int rectTop, int rectRight, int rectBottom, DesktopEnvironmentInfo env, bool adaptiveScaling)
        {
            if (!Enabled || !HasValidGeometry()) return false;
            int l, t, r, b;
            GetAdaptedBounds(env, adaptiveScaling, out l, out t, out r, out b);
            return rectLeft < r && rectRight > l && rectTop < b && rectBottom > t;
        }
    }
    public enum DesktopSortMode
    {
        Name = 0,
        Size = 1,
        ItemType = 2,
        DateModified = 3
    }

    public enum VerticalFlowDirection
    {
        TopToBottom = 0,
        BottomToTop = 1
    }

    public enum AppThemeMode
    {
        System = 0,
        Dark = 1,
        Light = 2
    }

    public enum DesktopAlignSide
    {
        Right = 0,
        Left = 1
    }

    [DataContract]
    public class AppSettings
    {
        [DataMember]
        public bool AutoArrangeEnabled { get; set; }

        [DataMember]
        public bool LayoutGuardEnabled { get; set; }

        [DataMember]
        public bool RestoreLayoutOnStartup { get; set; }

        [DataMember]
        public DesktopSortMode SortMode { get; set; }

        [DataMember]
        public bool SortAscending { get; set; }

        [DataMember]
        public VerticalFlowDirection FlowDirection { get; set; }

        [DataMember]
        public int RightMargin { get; set; }

        [DataMember]
        public int LeftMargin { get; set; }

        [DataMember]
        public int TopMargin { get; set; }

        [DataMember]
        public DesktopAlignSide SystemIconsAlign { get; set; }

        [DataMember]
        public DesktopAlignSide FoldersAlign { get; set; }

        [DataMember]
        public DesktopAlignSide FilesAlign { get; set; }

        [DataMember]
        public int BottomMargin { get; set; }

        [DataMember]
        public bool UseNativeGridSpacing { get; set; }

        [DataMember]
        public int CustomHorizontalSpacing { get; set; }

        [DataMember]
        public int CustomVerticalSpacing { get; set; }

        [DataMember]
        public bool AutoDisableNativeAutoArrange { get; set; }

        [DataMember]
        public bool AdaptiveDpiScaling { get; set; }

        [DataMember]
        public int DebounceMilliseconds { get; set; }

        [DataMember]
        public bool StartWithWindows { get; set; }

        [DataMember]
        public bool StartMinimizedToTray { get; set; }

        [DataMember]
        public bool MinimizeToTrayOnClose { get; set; }

        [DataMember]
        public AppThemeMode ThemeMode { get; set; }

        [DataMember]
        public string SeedColorHex { get; set; }

        [DataMember]
        public bool PureBlackDark { get; set; }

        [DataMember]
        public string LanguageCode { get; set; }

        [DataMember]
        public bool ExclusionZonesEnabled { get; set; }

        [DataMember]
        public List<ExclusionZone> ExclusionZones { get; set; }

        [DataMember]
        public bool AutoCheckUpdates { get; set; }

        [DataMember]
        public bool AutoInstallUpdates { get; set; }

        public AppSettings()
        {
            AutoArrangeEnabled = false;
            LayoutGuardEnabled = true;
            RestoreLayoutOnStartup = true;
            SortMode = DesktopSortMode.Name;
            SortAscending = true;
            FlowDirection = VerticalFlowDirection.TopToBottom;
            RightMargin = 12;
            LeftMargin = 12;
            TopMargin = 12;
            BottomMargin = 12;
            SystemIconsAlign = DesktopAlignSide.Right;
            FoldersAlign = DesktopAlignSide.Right;
            FilesAlign = DesktopAlignSide.Right;
            UseNativeGridSpacing = true;
            CustomHorizontalSpacing = 96;
            CustomVerticalSpacing = 96;
            AutoDisableNativeAutoArrange = true;
            AdaptiveDpiScaling = true;
            DebounceMilliseconds = 450;
            StartWithWindows = false;
            StartMinimizedToTray = false;
            MinimizeToTrayOnClose = true;
            ThemeMode = AppThemeMode.System;
            SeedColorHex = "#6750A4";
            PureBlackDark = false;
            LanguageCode = "auto";
            ExclusionZonesEnabled = true;
            ExclusionZones = new List<ExclusionZone>();
            AutoCheckUpdates = true;
            AutoInstallUpdates = false;
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            AdaptiveDpiScaling = true;
            AutoCheckUpdates = true;
            AutoInstallUpdates = false;
        }

        public static string SettingsDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DesktopRightAlign");
            }
        }

        public static string SettingsFilePath
        {
            get { return Path.Combine(SettingsDirectory, "settings.json"); }
        }

        public static string BackupFilePath
        {
            get { return Path.Combine(SettingsDirectory, "layout_backup.json"); }
        }

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    using (var fs = new FileStream(SettingsFilePath, FileMode.Open, FileAccess.Read))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(AppSettings));
                        var loaded = serializer.ReadObject(fs) as AppSettings;
                        if (loaded != null)
                        {
                            if (loaded.DebounceMilliseconds < 150) loaded.DebounceMilliseconds = 150;
                            if (loaded.CustomHorizontalSpacing < 48) loaded.CustomHorizontalSpacing = 48;
                            if (loaded.CustomVerticalSpacing < 48) loaded.CustomVerticalSpacing = 48;
                            if (loaded.ExclusionZones == null) loaded.ExclusionZones = new List<ExclusionZone>();
                            if (string.IsNullOrEmpty(loaded.LanguageCode)) loaded.LanguageCode = "auto";
                            if (string.IsNullOrEmpty(loaded.SeedColorHex)) loaded.SeedColorHex = "#6750A4";
                            return loaded;
                        }
                    }
                }
            }
            catch
            {
                // Fall back to defaults on corrupted file.
            }

            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                using (var fs = new FileStream(SettingsFilePath, FileMode.Create, FileAccess.Write))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AppSettings));
                    serializer.WriteObject(fs, this);
                }
            }
            catch
            {
                // Ignore transient I/O errors.
            }
        }
    }
}
