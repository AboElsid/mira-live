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
            Set("Paper", "#0B0F0E");
            Set("Surface", "#121917");
            Set("Field", "#0E1412");
            Set("BorderLine", "#21302A");
            Set("Ink", "#F1F7F4");
            Set("PrimaryInk", "#0B1A13");
            Set("Muted", "#8AA397");
            Set("Forest", "#101E19");
            Set("ForestControl", "#192D25");
            Set("ForestBorder", "#2B4A3E");
            Set("Lime", "#B8F25A");
            Set("Danger", "#F05252");
            Set("Green", "#6EE7B7");
            Set("GreenSoft", "#132B22");
            Set("GreenBorder", "#255E48");
            Set("LineHover", "#17221E");
            Set("OnForestMuted", "#A3C2B4");
            Set("ScrollThumb", "#2F453C");
        }
        else
        {
            Set("Paper", "#EEF2EE");
            Set("Surface", "#FFFFFF");
            Set("Field", "#F6F8F6");
            Set("BorderLine", "#DCE4DE");
            Set("Ink", "#13231B");
            Set("PrimaryInk", "#0E241A");
            Set("Muted", "#5C7267");
            Set("Forest", "#0F291E");
            Set("ForestControl", "#193B2D");
            Set("ForestBorder", "#2B5644");
            Set("Lime", "#C7F464");
            Set("Danger", "#E5484D");
            Set("Green", "#16794B");
            Set("GreenSoft", "#E4F5EC");
            Set("GreenBorder", "#A8DEC2");
            Set("LineHover", "#EDF4F0");
            Set("OnForestMuted", "#B8D4C5");
            Set("ScrollThumb", "#C2CFC7");
        }
    }
}
