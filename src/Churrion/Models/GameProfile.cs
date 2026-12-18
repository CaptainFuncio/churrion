using System.Globalization;
using HandheldLauncher.Services;

namespace HandheldLauncher.Models;

public class GameProfile
{
    public bool Favorite { get; set; }
    public bool Hidden { get; set; }
    public int? RefreshRate { get; set; }
    public bool LosslessScaling { get; set; }
    public int? SgdbGameId { get; set; }
    public string? SgdbGameName { get; set; }
    public LosslessOptions? Lossless { get; set; }
    public string? LsExe { get; set; }
    public string? CustomTitle { get; set; }
    public int? OverlayLevel { get; set; }

    public bool IsEmpty => !Favorite && !Hidden && RefreshRate == null &&
                           !LosslessScaling && SgdbGameId == null && CustomTitle == null && OverlayLevel == null && (Lossless == null || Lossless.IsEmpty);
}

public class LosslessOptions
{
    public string? ScalingType { get; set; }
    public double? ScaleFactor { get; set; }
    public int? Sharpness { get; set; }
    public string? FrameGeneration { get; set; }
    public string? Lsfg3Mode { get; set; }
    public int? Lsfg3Multiplier { get; set; }
    public int? Lsfg3Target { get; set; }
    public string? Lsfg2Mode { get; set; }
    public int? FlowScale { get; set; }
    public string? LsfgSize { get; set; }
    public bool? DrawFps { get; set; }
    public string? CaptureApi { get; set; }
    public bool? Hdr { get; set; }
    public bool? Gsync { get; set; }
    public int? MaxFrameLatency { get; set; }

    public bool IsEmpty => ToElements().Count == 0;

    public Dictionary<string, string> ToElements()
    {
        var d = new Dictionary<string, string>();
        static string B(bool v) => v ? "true" : "false";
        static string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        if (ScalingType != null) d["ScalingType"] = ScalingType;
        if (ScaleFactor is double f)
        {
            d["ScalingMode"] = f <= 0 ? "Auto" : "Custom";
            if (f > 0) d["ScaleFactor"] = f.ToString(CultureInfo.InvariantCulture);
        }
        if (Sharpness is int s) d["Sharpness"] = I(s);
        if (FrameGeneration != null) d["FrameGeneration"] = FrameGeneration;
        if (Lsfg3Mode != null) d["LSFG3Mode1"] = Lsfg3Mode;
        if (Lsfg3Multiplier is int m) d["LSFG3Multiplier"] = I(m);
        if (Lsfg3Target is int t) d["LSFG3Target"] = I(t);
        if (Lsfg2Mode != null) d["LSFG2Mode"] = Lsfg2Mode;
        if (FlowScale is int fs) d["LSFGFlowScale"] = I(fs);
        if (LsfgSize != null) d["LSFGSize"] = LsfgSize;
        if (DrawFps is bool fps) d["DrawFps"] = B(fps);
        if (CaptureApi != null) d["CaptureApi"] = CaptureApi;
        if (Hdr is bool h) d["HdrSupport"] = B(h);
        if (Gsync is bool g) d["GsyncSupport"] = B(g);
        if (MaxFrameLatency is int l) d["MaxFrameLatency"] = I(l);
        return d;
    }
}
