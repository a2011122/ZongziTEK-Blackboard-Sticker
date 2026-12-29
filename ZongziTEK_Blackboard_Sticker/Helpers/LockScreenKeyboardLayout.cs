using System;
using System.Windows;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class LockScreenKeyboardLayout
    {
        public const string ModeDefault = "default";
        public const string ModeAdaptive = "adaptive";
        public const string ModeCustom = "custom";
        public const string LayoutNumeric = "num";
        public const string LayoutLetters = "abc";
        public const string LayoutSymbols = "sym";

        public static string NormalizeMode(string mode)
        {
            if (string.Equals(mode, ModeAdaptive, StringComparison.OrdinalIgnoreCase)) return ModeAdaptive;
            if (string.Equals(mode, ModeCustom, StringComparison.OrdinalIgnoreCase)) return ModeCustom;
            return ModeDefault;
        }

        public static Size ComputeSize(double screenWidth, double screenHeight, DpiScale dpi, LockConfig config, string layout)
        {
            if (screenWidth <= 0) screenWidth = SystemParameters.WorkArea.Width;
            if (screenHeight <= 0) screenHeight = SystemParameters.WorkArea.Height;
            string mode = NormalizeMode(config != null ? config.KeyboardSizeMode : ModeDefault);
            double width;
            double height;

            if (mode == ModeAdaptive)
            {
                double targetHeightDip = CmToDip(9.7, dpi);
                double targetWidthDip = CmToDip(layout == LayoutNumeric ? 11.0 : 15.0, dpi);
                double maxHeight = Math.Max(160, screenHeight * 0.42);
                double maxWidth = Math.Max(240, screenWidth * 0.90);
                double scale = Math.Min(1.0, Math.Min(maxHeight / targetHeightDip, maxWidth / targetWidthDip));
                height = targetHeightDip * scale;
                width = targetWidthDip * scale;
            }
            else if (mode == ModeCustom)
            {
                width = config != null ? config.KeyboardWidth : 480;
                height = config != null ? config.KeyboardHeight : 300;
                double maxWidth = Math.Max(220, screenWidth * 0.95);
                double maxHeight = Math.Max(150, screenHeight * 0.55);
                width = Math.Max(220, Math.Min(maxWidth, width));
                height = Math.Max(150, Math.Min(maxHeight, height));
            }
            else
            {
                width = Math.Max(280, Math.Min(520, screenHeight * 0.42));
                height = Math.Max(196, Math.Min(312, screenHeight * 0.29));
            }

            return new Size(width, height);
        }

        public static double DipToCm(double dip, DpiScale dpi)
        {
            double pixelsPerInch = dpi.PixelsPerInchX > 0 ? dpi.PixelsPerInchX : 96.0;
            double scale = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            return dip * scale / pixelsPerInch * 2.54;
        }

        public static double CmToDip(double cm, DpiScale dpi)
        {
            double pixelsPerInch = dpi.PixelsPerInchX > 0 ? dpi.PixelsPerInchX : 96.0;
            double scale = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            return cm / 2.54 * pixelsPerInch / scale;
        }
    }
}