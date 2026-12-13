namespace clipper.Services;

public static class BuiltInProviders
{
    public static LlmService Create(HttpClient client, IAppLog? log = null) => new([
        new OpenAiProvider(client), new AnthropicProvider(client), new GeminiProvider(client)
    ], log);
}
