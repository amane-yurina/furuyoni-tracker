using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace Furuyoni;

public partial class ReplaySharingWindow : Window
{
    internal ReplaySharingWindow(Uri privacyPolicyUri)
    {
        InitializeComponent();
        PrivacyLink.NavigateUri = privacyPolicyUri;
        Loaded += (_, _) => SkipButton.Focus();
    }

    void Accept(object sender, RoutedEventArgs e) => DialogResult = true;

    void OpenPrivacyPolicy(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Win32Exception) { MessageBox.Show(this, e.Uri.AbsoluteUri, L.T("replaySharingPrivacy")); }
    }
}
