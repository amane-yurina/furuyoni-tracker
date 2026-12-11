using System.IO;
using System.Net.Http;
namespace Furuyoni;
public partial class MainWindow
{
    string ImageFolder => settings.Images.Length > 0 ? settings.Images : installer.Folder;
    string imageState = "";
    string imageFailure = "";
    long imageBytes;
    bool installing;

    void UpdateImageStatus()
    {
        AssetStatus.Text = settings.Images.Length != 0 || imageState.Length == 0 ? "" :
            imageState == "fetchImages" ? L.T(imageState, imageBytes >> 20) : L.T(imageState);
        AssetStatus.ToolTip = imageFailure.Length > 0 ? imageFailure : AssetStatus.Text;
    }
    internal async Task EnsureImages()
    {
        if (installing || settings.Images.Length > 0 || closed) return;
        if (installer.Ready)
        {
            imageState = "imagesReady";
            UpdateImageStatus();
            return;
        }
        installing = true;
        imageFailure = "";
        imageBytes = 0;
        imageState = "fetchImages";
        UpdateImageStatus();
        var progress = new Progress<long>(bytes =>
        {
            if (closed || !installing) return;
            imageBytes = bytes;
            imageState = bytes < 0 ? "extractImages" : "fetchImages";
            UpdateImageStatus();
        });
        try
        {
            await Task.Run(() => installer.Install(progress, lifetime.Token));
            if (!closed && settings.Images.Length == 0) LoadImages(installer.Folder);
            imageState = "imagesReady";
        }
        catch (OperationCanceledException) when (closed) { }
        catch (Exception e) when (ReplayLibrary.Recoverable(e) || e is HttpRequestException or OperationCanceledException or NotSupportedException)
        {
            imageFailure = e.Message;
            imageState = "imageFailure";
        }
        finally
        {
            installing = false;
            if (!closed) UpdateImageStatus();
        }
    }
}
