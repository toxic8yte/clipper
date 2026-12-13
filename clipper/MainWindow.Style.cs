using clipper.Services;
using MenuItem = System.Windows.Controls.MenuItem;
using Outfit = clipper.Services.Top;

namespace clipper;

public partial class MainWindow
{
    private void SaveStyle()
    {
        if (!styles.TrySave(style))
            SetStatus("Не удалось сохранить настройки внешнего вида.");
    }

    private async void SetOutfit(Outfit top, Headwear head)
    {
        Action dress;
        try { dress = wardrobe.Prepare("default", top, head); }
        catch (Exception ex) when (ex is System.IO.IOException or FormatException or NotSupportedException
            or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            SetStatus("Не удалось загрузить одежду. Проверьте файлы гардероба.");
            return;
        }
        if (style.Character != "default") await SelectCharacterAsync("default", greet: false);
        if (style.Character != "default") return;
        style.Top = top;
        style.Head = head;
        dress();
        SaveStyle();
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
            profile => { personality.Profile = profile; Say(personality.Speak("Профиль выбран.")); SaveStyle(); }));
        menu.Items.Add(Options("Характер", personality.Tone,
            ["Обычный", "Дружелюбный", "Ироничный", "Спокойный", "Энергичный", "Любопытный", "Прямой", "Саркастичный", "Депрессивный"],
            tone => { personality.Tone = tone; Say(personality.Speak("Обычный характер.")); SaveStyle(); }));
    }
}
