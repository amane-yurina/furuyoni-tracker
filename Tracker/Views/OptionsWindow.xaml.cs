using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Navigation;
using Microsoft.Win32;
namespace Furuyoni;
public partial class OptionsWindow : Window
{
    AppSettings value;
    readonly WindowZoom zoomSize;
    readonly Action<AppSettings> apply;
    readonly Func<Window,bool?>? changeReplaySharing;
    static readonly string[] Codes=["ko","ja","en","system"];
    bool ready;
    internal OptionsWindow(AppSettings settings,Action<AppSettings> apply,Func<Window,bool?>? changeReplaySharing=null)
    {
        InitializeComponent();
        zoomSize = new(this);
        this.apply=apply;
        this.changeReplaySharing=changeReplaySharing;
        value=settings;
        ReplaySharingOptions.Visibility=changeReplaySharing == null ? Visibility.Collapsed : Visibility.Visible;
        foreach (string name in new[]{"한국어","日本語","English"}) Languages.Items.Add(name);
        var systemOption=new ComboBoxItem();
        systemOption.SetResourceReference(ContentControl.ContentProperty,"systemLanguage");
        Languages.Items.Add(systemOption);
        Languages.SelectedIndex=Array.IndexOf(Codes,value.Language);
        Scales.ItemsSource=AppSettings.Steps.Select(x=>x+"%").ToArray();
        Scales.SelectedIndex=Array.IndexOf(AppSettings.Steps,value.Zoom);
        PreviewKeyDown+=(_,e)=> { if(MainWindow.ZoomKey(e,value.Zoom) is int zoom) Scales.SelectedIndex=Array.IndexOf(AppSettings.Steps,zoom); };
        Loaded+=(_,_)=> {
            if(Owner is MainWindow main) DownloadInfo.SetBinding(TextBlock.TextProperty,
                new System.Windows.Data.Binding("Text"){ Source=main.AssetStatus });
        };
        ready=true;
        Display();
    }
    void Changed(object sender,SelectionChangedEventArgs e)
    {
        if(!ready) return;
        value=value with { Language=Codes[Languages.SelectedIndex], Zoom=AppSettings.Steps[Scales.SelectedIndex] };
        apply(value); Display();
    }
    void Display()
    {
        zoomSize.Set(value.Zoom);
        Panel.LayoutTransform=new ScaleTransform(value.Zoom/100d,value.Zoom/100d);
        ImagePath.Text=value.Images.Length==0?L.T("autoImages"):value.Images;
        ReplaySharingButton.SetResourceReference(ContentControl.ContentProperty,
            value.ShareReplays == true ? "replaySharingDisable" : "replaySharingEnable");
    }
    void ToggleReplaySharing(object sender,RoutedEventArgs e)
    {
        if (changeReplaySharing == null) return;
        value=value with { ShareReplays=changeReplaySharing(this) };
        Display();
    }
    async void UseAuto(object sender,RoutedEventArgs e)
    {
        if (Owner is not MainWindow main) return;
        value=value with { Images="" };
        apply(value);
        Display();
        await main.EnsureImages();
    }
    void Pick(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFolderDialog {Title=L.T("images")};
        if(dialog.ShowDialog(this)!=true) return;
        value=value with {Images=dialog.FolderName};
        apply(value); Display();
    }
    void Browse(object sender,RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri){UseShellExecute=true});
        e.Handled=true;
    }
}
