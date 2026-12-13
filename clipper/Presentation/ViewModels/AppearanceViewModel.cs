using clipper.Services;

namespace clipper.ViewModels;

public sealed class AppearanceViewModel
{
    private static readonly int[] sizes = [30, 40, 50, 60, 75, 90, 100, 125, 150];
    public static IReadOnlyList<int> Sizes { get; } = Array.AsReadOnly(sizes);
    private readonly CompanionSession session;
    private readonly IStyleStore store;
    private readonly Func<Top, Headwear, Action> prepare;
    private readonly Action<string> status;
    private Personalization Style => session.Style;
    public int Scale => Style.Scale;
    public Top Top => Style.Top;
    public Headwear Head => Style.Head;
    public Tone Tone => Style.Current().Tone;
    public Profile Profile => Style.Current().Profile;
    public bool IsClassic => Style.Character == "default";
    public event Action<int>? Resized;

    public AppearanceViewModel(CompanionSession session, IStyleStore store,
        Func<Top, Headwear, Action> prepare, Action<string> status)
    {
        this.session = session;
        this.store = store;
        this.prepare = prepare;
        this.status = status;
        if (!sizes.Contains(Scale)) Style.Scale = 60;
    }

    public void ScaleBy(int delta) =>
        Resize(sizes[Math.Clamp(Array.IndexOf(sizes, Scale) + Math.Sign(delta), 0, sizes.Length - 1)]);

    public void Resize(int percent)
    {
        if (!sizes.Contains(percent) || percent == Scale) return;
        Style.Scale = percent;
        Resized?.Invoke(percent);
        Save();
    }

    public void SelectProfile(Profile profile)
    {
        Style.Current().Profile = profile;
        session.ConfirmStyle("Профиль выбран.");
        Save();
    }

    public void SelectTone(Tone tone)
    {
        Style.Current().Tone = tone;
        session.ConfirmStyle("Обычный характер.");
        Save();
    }

    public async Task DressAsync(Top top, Headwear head)
    {
        Action apply;
        try { apply = prepare(top, head); }
        catch (Exception ex) when (ex is IOException or FormatException or NotSupportedException
            or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            status("Не удалось загрузить одежду. Проверьте файлы гардероба.");
            return;
        }
        if (!IsClassic) await session.SelectAsync("default", greet: false);
        if (!IsClassic) return;
        Style.Top = top;
        Style.Head = head;
        apply();
        Save();
    }

    private void Save()
    {
        if (!store.TrySave(Style)) status("Не удалось сохранить настройки внешнего вида.");
    }
}
