using clipper.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Image = System.Windows.Controls.Image;
using MenuItem = System.Windows.Controls.MenuItem;
using Outfit = clipper.Services.Top;

namespace clipper;

public partial class MainWindow
{
    private readonly Personalization style = Personalization.Load();

    private void Dress()
    {
        Wardrobe.Children.Clear();
        if (style.Character != "default") return;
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
            Wardrobe.Children.Add(item);
        }
        if (style.Top == Outfit.Jacket) Wear("jacket", 261, 440, 556, 413, 11);
        if (style.Top == Outfit.Shirt) Wear("shirt", 256, 440, 570, 425, 11);
        if (style.Head == Headwear.Headphones) Wear("headphones", 168, -34, 858, 326, 15);
        if (style.Head == Headwear.Hat) Wear("hat", 361, -87, 552, 291, 15);
    }

    private void SetOutfit(Outfit top, Headwear head)
    {
        style.Top = top;
        style.Head = head;
        if (style.Character != "default") ChangeArchetype("default");
        else
        {
            Dress();
            style.Save();
        }
    }

    private static MenuItem Options<T>(string title, T selected, string[] labels, Action<T> select)
        where T : struct, Enum
    {
        var menu = new MenuItem { Header = title };
        foreach (var value in Enum.GetValues<T>())
        {
            var item = new MenuItem { Header = labels[Convert.ToInt32(value)], IsChecked = value.Equals(selected) };
            item.Click += (_, _) => select(value);
            menu.Items.Add(item);
        }
        return menu;
    }

    private void AddStyleMenus(System.Windows.Controls.ContextMenu menu)
    {
        var characters = new MenuItem { Header = "Персонаж" };
        foreach (var id in archetypeService.GetAvailableArchetypeIds().OrderBy(id => id != "default").ThenBy(id => id))
        {
            var item = new MenuItem { Header = new ArchetypeService(id).Current.DisplayName, IsChecked = style.Character == id };
            item.Click += (_, _) => ChangeArchetype(id);
            characters.Items.Add(item);
        }
        menu.Items.Add(characters);
        var clothes = new MenuItem { Header = "Гардероб Скрепыша" };
        void Preset(string label, Outfit top, Headwear head)
        {
            var item = new MenuItem { Header = label, IsChecked = style.Character == "default" && style.Top == top && style.Head == head };
            item.Click += (_, _) => SetOutfit(top, head);
            clothes.Items.Add(item);
        }
        Preset("Синтвейвер", Outfit.Jacket, Headwear.Headphones);
        Preset("Майами 80-х", Outfit.Shirt, Headwear.Hat);
        Preset("Снять всё", Outfit.None, Headwear.None);
        clothes.Items.Add(new System.Windows.Controls.Separator());
        clothes.Items.Add(Options("Одежда", style.Top, ["Без одежды", "Неоновая куртка", "Гавайская рубашка"],
            top => SetOutfit(top, style.Head)));
        clothes.Items.Add(Options("Аксессуар", style.Head, ["Без аксессуара", "Наушники", "Шляпа"],
            head => SetOutfit(style.Top, head)));
        menu.Items.Add(clothes);
        var personality = style.Current();
        menu.Items.Add(Options("Нейропрофиль", personality.Profile,
            ["Обычный", "СДВГ", "РАС", "СДВГ + РАС", "Дислексия", "Дискалькулия", "Сенсорная чувствительность", "БАР · смена ритма"],
            profile => { personality.Profile = profile; style.Save(); Say(personality.Speak("Профиль выбран.")); }));
        menu.Items.Add(Options("Характер", personality.Tone,
            ["Обычный", "Дружелюбный", "Ироничный", "Спокойный", "Энергичный", "Любопытный", "Прямой", "Саркастичный", "Депрессивный"],
            tone => { personality.Tone = tone; style.Save(); Say(personality.Speak("Обычный характер.")); }));
    }
}
