using System.Windows;
using System.Windows.Media;

namespace Mira.Desktop;

public partial class App : Application
{
    internal static void ApplyTheme(bool dark)
    {
        if (Current?.Resources is not { } resources) return;

        void Set(string key, string hex) => resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        if (dark)
        {
            Set("Paper", "#0D090A");
            Set("Surface", "#161012");
            Set("Field", "#110C0D");
            Set("BorderLine", "#301E22");
            Set("Ink", "#F8F1F2");
            Set("PrimaryInk", "#FFFFFF");
            Set("Muted", "#A89196");
            Set("Forest", "#1E0D11");
            Set("ForestControl", "#2D141A");
            Set("ForestBorder", "#4F232D");
            Set("Lime", "#FF334B");
            Set("Danger", "#B91C1C");
            Set("Green", "#FF7588");
            Set("GreenSoft", "#291117");
            Set("GreenBorder", "#5E2230");
            Set("LineHover", "#1E1316");
            Set("OnForestMuted", "#D4B4BA");
            Set("ScrollThumb", "#472A31");
        }
        else
        {
            Set("Paper", "#F5EFEF");
            Set("Surface", "#FFFFFF");
            Set("Field", "#FAF5F6");
            Set("BorderLine", "#E8D8DC");
            Set("Ink", "#211114");
            Set("PrimaryInk", "#FFFFFF");
            Set("Muted", "#755A60");
            Set("Forest", "#240B10");
            Set("ForestControl", "#38121A");
            Set("ForestBorder", "#5C212E");
            Set("Lime", "#E6243E");
            Set("Danger", "#991B1B");
            Set("Green", "#C81E38");
            Set("GreenSoft", "#FDE8EC");
            Set("GreenBorder", "#F5B8C3");
            Set("LineHover", "#F9ECEF");
            Set("OnForestMuted", "#DFC2C8");
            Set("ScrollThumb", "#D4B8BF");
        }
    }
}
