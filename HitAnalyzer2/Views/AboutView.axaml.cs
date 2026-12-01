using Avalonia.Controls;
using System.Reflection;

namespace HitAnalyzer2.Views;

public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();
        var version = typeof(AboutView).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0];
        VersionText.Text = $"Version {version?.Replace('-', ' ')}";
    }
}
