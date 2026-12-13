using System.Windows.Controls;
using System.Windows.Media;
using Image = System.Windows.Controls.Image;
using Outfit = clipper.Services.Top;

namespace clipper.Services;

internal sealed class WardrobeRenderer(Canvas canvas)
{
    public Action Prepare(string id, Outfit top, Headwear head)
    {
        if (id != "default") return canvas.Children.Clear;
        var items = new List<Image>();
        void Wear(string asset, double x, double y, double width, double height, double angle)
        {
            var item = new Image
            {
                Source = ImageService.Load($"original/wardrobe/{asset}/base.png"),
                Width = width, Height = height, Stretch = Stretch.Fill,
                RenderTransformOrigin = new System.Windows.Point(.5, .5),
                RenderTransform = new RotateTransform(angle)
            };
            Canvas.SetLeft(item, x);
            Canvas.SetTop(item, y);
            items.Add(item);
        }
        if (top == Outfit.Jacket) Wear("jacket", 261, 440, 556, 413, 11);
        if (top == Outfit.Shirt) Wear("shirt", 256, 440, 570, 425, 11);
        if (head == Headwear.Headphones) Wear("headphones", 168, -34, 858, 326, 15);
        if (head == Headwear.Hat) Wear("hat", 361, -87, 552, 291, 15);
        return () =>
        {
            canvas.Children.Clear();
            foreach (var item in items) canvas.Children.Add(item);
        };
    }
}
