// Phase 3 presentation split: ManageGameWindow member group.
using Avalonia.Controls;
using Avalonia.Media.Imaging;


namespace OptiscalerClient.Views
{
    public partial class ManageGameWindow
    {
        private void TrySetCoverImage(Image? image, string? coverPath)
        {
            if (image == null || string.IsNullOrWhiteSpace(coverPath)) return;

            try
            {
                if (File.Exists(coverPath))
                {
                    image.Source = new Bitmap(coverPath);
                }
            }
            catch
            {
                // Ignore invalid images to avoid breaking the dialog
            }
        }
    }
}
