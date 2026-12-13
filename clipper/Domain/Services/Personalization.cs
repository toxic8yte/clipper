namespace clipper.Services;

public enum Profile { Default, Adhd, Autism, Combined, Dyslexia, Dyscalculia, Sensitive, Bipolar }
// Сохранённые настройки используют числовые значения. Новые варианты добавляем в конец.
public enum Tone { Default, Friendly, Ironic, Calm, Energetic, Curious, Direct, Sarcastic, Depressive }
public enum Top { None, Jacket, Shirt }
public enum Headwear { None, Headphones, Hat }

public sealed class Personality
{
    public Profile Profile { get; set; }
    public Tone Tone { get; set; }

    // Игровой ритм привязан к часам, чтобы смена персонажа не сбрасывала фазу.
    private bool LowEnergy(DateTimeOffset now) => Profile == Profile.Bipolar && now.Minute >= 30;
    public bool Quiet(DateTimeOffset now) => Profile is Profile.Sensitive or Profile.Autism ||
        Tone is Tone.Calm or Tone.Depressive || LowEnergy(now);
    public TimeSpan Delay(TimeSpan original, DateTimeOffset now) => original * (Profile switch
    {
        Profile.Adhd => 0.65,
        Profile.Autism => 1.5,
        Profile.Combined => 1.2,
        Profile.Dyslexia => 1.35,
        Profile.Dyscalculia => 1.15,
        Profile.Sensitive => 2.5,
        Profile.Bipolar => LowEnergy(now) ? 2.0 : 0.75,
        _ => 1.0
    });

    public string Speak(string fallback, DateTimeOffset now, Random random, bool automatic = false)
    {
        string[] phrases = Tone switch
        {
            Tone.Friendly => ["Я рядом. Начнём вместе?", "Уже есть прогресс. Сохраним?"],
            Tone.Ironic => ["Ещё вкладка, и точно за работу.", "План отличный. Осталось начать."],
            Tone.Sarcastic => [
                "Сохраняться? Зачем? Любим же сюрпризы.",
                "Да, назови файл «финал». В этот раз я верю.",
                "Я бы похлопал, но я скрепка.",
                "Кто бы мог подумать, что дедлайн наступит в срок?",
                "Пять минут в интернете. Прошло всего два часа."
            ],
            Tone.Depressive => [
                "Я сегодня даже бумагу держу через силу.",
                "За окном серо. У меня тут тоже.",
                "Можно я просто побуду рядом?",
                "Открыл блокнот. Посидел. Закрыл блокнот.",
                "Сегодня и один маленький шаг сойдёт."
            ],
            Tone.Calm => ["Можно выдохнуть. Я подожду.", "Давай без спешки."],
            Tone.Energetic => ["Погнали! Первый шаг за тобой.", "Есть искра! Лови идею."],
            Tone.Curious => ["А что будет, если попробовать иначе?", "Какой тут самый интересный кусок?"],
            Tone.Direct => ["Сохрани работу.", "Выбери главную задачу."],
            _ => []
        };
        var cue = Profile switch
        {
            Profile.Adhd => "Запиши идею, пока она здесь.",
            Profile.Autism => "Сверимся с планом.",
            Profile.Combined => "Новая идея? Добавим в план.",
            Profile.Dyslexia => "По одной строке.",
            Profile.Dyscalculia => "Можно свериться с калькулятором.",
            Profile.Sensitive => "Пауза тоже подойдёт.",
            Profile.Bipolar => LowEnergy(now) ? "Я пока на тихом ходу." : "У меня полно идей!",
            _ => ""
        };
        string line = automatic || phrases.Length == 0 ? fallback : phrases[random.Next(phrases.Length)];
        if (automatic && Tone != Tone.Default)
            line = (Tone switch
            {
                Tone.Friendly => "Я рядом! ", Tone.Ironic => "Ну конечно. ",
                Tone.Sarcastic => random.Next(2) == 0 ? "Вот это поворот. " : "Гениально. ",
                Tone.Depressive => random.Next(2) == 0 ? "Эх… " : "Тихонько напомню… ",
                Tone.Calm => "Без спешки. ", Tone.Energetic => "Погнали! ",
                Tone.Curious => "Интересно… ", Tone.Direct => "К делу. ", _ => ""
            }) + line;
        if (cue.Length == 0) return line;
        if (Profile == Profile.Dyslexia) line = line.Replace(". ", ".\n");
        return automatic ? line : cue + "\n" + line;
    }
}

public sealed class Personalization
{
    public string Character { get; set; } = "default";
    public int Scale { get; set; } = 60;
    public Top Top { get; set; }
    public Headwear Head { get; set; }
    public Dictionary<string, Personality> Profiles { get; set; } = new();

    public Personality Current()
    {
        if (!Profiles.TryGetValue(Character, out var personality) || personality == null)
            Profiles[Character] = personality = new();
        return personality;
    }
}
