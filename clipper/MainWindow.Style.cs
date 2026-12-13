using clipper.Services;
using System.Windows.Input;
using ContextMenu = System.Windows.Controls.ContextMenu;
using Separator = System.Windows.Controls.Separator;
using MenuItem = System.Windows.Controls.MenuItem;
using Outfit = clipper.Services.Top;

namespace clipper;

public partial class MainWindow
{
    private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu();
        var phraseItem = new MenuItem { Header = "Сказать что-нибудь", Command = model.Speak };
        var currentWindowItem = new MenuItem { Header = "Что я сейчас вижу?", Command = model.Describe };
        var settingsItem = new MenuItem { Header = "Настройки LLM и промпты…" };
        settingsItem.Click += (_, _) => OpenSettings();
        var characters = new MenuItem { Header = "Персонаж" };
        foreach (var persona in model.Characters)
        {
            var item = new MenuItem
            {
                Header = persona.DisplayName, IsCheckable = true, IsChecked = model.CharacterId == persona.Id
            };
            item.Click += async (_, _) => await ChangeArchetypeAsync(persona.Id);
            characters.Items.Add(item);
        }
        var resetItem = new MenuItem { Header = "Вернуться в угол" };
        resetItem.Click += (_, _) => MoveToBottomRight();
        var hideItem = new MenuItem { Header = "Спрятаться в трей" };
        hideItem.Click += (_, _) => HideToTray();
        var exitItem = new MenuItem { Header = "Выйти" };
        exitItem.Click += (_, _) => ExitFromTray();
        var chatItem = new MenuItem { Header = "Открыть чат…" };
        chatItem.Click += (_, _) => OpenChat();
        menu.Items.Add(chatItem);
        menu.Items.Add(SizeMenu());
        menu.Items.Add(phraseItem);
        menu.Items.Add(currentWindowItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(characters);
        AddStyleMenus(menu);
        menu.Items.Add(new Separator());
        if (updates != null)
        {
            var tools = new MenuItem { Header = "Обновления и журналы" };
            var check = new MenuItem { Header = "Проверить обновления…" };
            check.Click += async (_, _) => await updates.CheckAsync(true);
            var daily = new MenuItem { Header = "Проверять раз в сутки", IsChecked = updates.Enabled };
            daily.Click += (_, _) => updates.Toggle();
            var logs = new MenuItem { Header = "Открыть папку журналов" };
            logs.Click += (_, _) => updates.OpenLogs();
            tools.Items.Add(check);
            tools.Items.Add(daily);
            tools.Items.Add(logs);
            menu.Items.Add(tools);
        }
        menu.Items.Add(resetItem);
        menu.Items.Add(hideItem);
        menu.Items.Add(exitItem);
        menu.IsOpen = true;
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
        var style = model.Appearance;
        var clothes = new MenuItem { Header = "Гардероб Скрепыша" };
        void Preset(string label, Outfit top, Headwear head)
        {
            var item = new MenuItem { Header = label, IsChecked = style.IsClassic && style.Top == top && style.Head == head };
            item.Click += async (_, _) => await style.DressAsync(top, head);
            clothes.Items.Add(item);
        }
        Preset("Синтвейвер", Outfit.Jacket, Headwear.Headphones);
        Preset("Майами 80-х", Outfit.Shirt, Headwear.Hat);
        Preset("Снять всё", Outfit.None, Headwear.None);
        clothes.Items.Add(new System.Windows.Controls.Separator());
        clothes.Items.Add(Options("Одежда", style.Top, ["Без одежды", "Неоновая куртка", "Гавайская рубашка"],
            async top => await style.DressAsync(top, style.Head)));
        clothes.Items.Add(Options("Аксессуар", style.Head, ["Без аксессуара", "Наушники", "Шляпа"],
            async head => await style.DressAsync(style.Top, head)));
        menu.Items.Add(clothes);
        menu.Items.Add(Options("Нейропрофиль", style.Profile,
            ["Обычный", "СДВГ", "РАС", "СДВГ + РАС", "Дислексия", "Дискалькулия", "Сенсорная чувствительность", "БАР · смена ритма"],
            style.SelectProfile));
        menu.Items.Add(Options("Характер", style.Tone,
            ["Обычный", "Дружелюбный", "Ироничный", "Спокойный", "Энергичный", "Любопытный", "Прямой", "Саркастичный", "Депрессивный"],
            style.SelectTone));
    }
}
