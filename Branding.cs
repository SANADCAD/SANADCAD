using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CadSketch {
internal static class ProgramBranding {
    static readonly Lazy<BitmapSource> appIcon = new(() => LoadImage("sanadcad.ico"));
    static readonly Lazy<BitmapSource> fullLogo = new(() => LoadImage("sanadcad_logo.png"));

    internal static BitmapSource AppIcon => appIcon.Value;
    internal static BitmapSource FullLogo => fullLogo.Value;

    static BitmapSource LoadImage(string name) {
        using var stream = typeof(ProgramBranding).Assembly.GetManifestResourceStream("CadSketch.Assets." + name)
            ?? throw new InvalidOperationException("Missing application artwork: " + name);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
        frame.Freeze();
        return frame;
    }

    internal static Image CreateLogo(double width) {
        var image = new Image {
            Source = FullLogo,
            Width = width,
            Height = width * FullLogo.PixelHeight / FullLogo.PixelWidth,
            Stretch = Stretch.Uniform,
            SnapsToDevicePixels = true
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        AutomationProperties.SetName(image, "SANAD CAD · سند كاد · ENGINEERING WITHOUT LIMITS");
        return image;
    }
}

public partial class MainWindow {
    Button CreateBrandButton() {
        var button = new Button {
            Content = ProgramBranding.CreateLogo(128),
            Padding = new Thickness(4, 0, 4, 0),
            Margin = new Thickness(10, 2, 12, 2),
            Background = Brushes.White,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "About SANAD CAD · حول سند كاد"
        };
        AutomationProperties.SetName(button, "About SANAD CAD · حول سند كاد");
        button.Click += (s, e) => ShowAbout();
        return button;
    }

    void ShowAbout() {
        var dialog = new Window {
            Owner = this,
            Title = "About SANAD CAD · حول سند كاد",
            Icon = ProgramBranding.AppIcon,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Background = Brushes.White,
            FontFamily = FontFamily,
            FontSize = 13,
            Foreground = Ink,
            UseLayoutRounding = true
        };
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(ProgramBranding.CreateLogo(340));
        panel.Children.Add(new TextBlock {
            Text = "Version " + typeof(MainWindow).Assembly.GetName().Version.ToString(3),
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = Muted,
            Margin = new Thickness(0, 12, 0, 16)
        });
        panel.Children.Add(new TextBlock {
            Text = "Native 3D modeling workspace\nMesh modeling · CAD lines · Materials · D3D11 PBR Render",
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center
        });
        panel.Children.Add(new TextBlock {
            Text = "GPU: " + GpuInfo.DetectGpuName(),
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 12, 0, 20)
        });
        var close = new Button {
            Content = "Close",
            IsDefault = true,
            IsCancel = true,
            MinWidth = 90,
            Padding = new Thickness(12, 6, 12, 6),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        close.Click += (s, e) => dialog.Close();
        panel.Children.Add(close);
        dialog.Content = panel;
        dialog.ShowDialog();
    }
}
}
