using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

var token = Environment.GetEnvironmentVariable("TELEGRAM_BOT_TOKEN");
if (string.IsNullOrWhiteSpace(token))
{
    Console.WriteLine("TELEGRAM_BOT_TOKEN не задан.");
    Console.WriteLine("Создайте бота через @BotFather и задайте токен:");
    Console.WriteLine("$env:TELEGRAM_BOT_TOKEN=\"ваш-токен\"");
    Console.WriteLine("Затем снова запустите проект.");
    return;
}

var apiBaseUrl = Environment.GetEnvironmentVariable("AI_TRAVEL_API_URL") ?? "http://localhost:5115";
using var httpClient = new HttpClient { BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(30) };
var openRouterKey = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
var openRouterModel = Environment.GetEnvironmentVariable("OPENROUTER_MODEL") ?? "openrouter/free";
using var openRouterClient = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
var bot = new TelegramBotClient(token);
using var cancellation = new CancellationTokenSource();

Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    cancellation.Cancel();
};

var handler = new DefaultUpdateHandler(
    async (botClient, update, ct) =>
    {
        if (update.Message?.Text is not { } text)
            return;

        var chatId = update.Message.Chat.Id;
        if (text.Equals("/start", StringComparison.OrdinalIgnoreCase))
        {
            await botClient.SendMessage(
                chatId,
                "AI Travel Assistant готов.\nОтправьте запрос клиента одним сообщением, например:\n" +
                "Клиент: семья из трёх человек, Турция, 7 ночей, июль, бюджет до 250 000 рублей, отель 4 звезды, питание All Inclusive.",
                cancellationToken: ct);
            return;
        }

        await botClient.SendMessage(chatId, "Подбираю варианты...", cancellationToken: ct);
        try
        {
            using var response = await httpClient.PostAsJsonAsync(
                "api/packages/search",
                new { text },
                ct);

            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                await botClient.SendMessage(chatId, $"API вернул ошибку {(int)response.StatusCode}. Проверьте, запущен ли AI Travel Assistant API.", cancellationToken: ct);
                return;
            }

            var aiRanking = await TryGetAiRankingAsync(
                openRouterClient,
                openRouterKey,
                openRouterModel,
                text,
                body,
                ct);
            var report = FormatSearchResponse(body, aiRanking);
            await SendChunksAsync(botClient, chatId, report, ct);
        }
        catch (Exception ex)
        {
            await botClient.SendMessage(
                chatId,
                $"Не удалось получить варианты: {ex.Message}\nПроверьте, что API доступен по адресу {apiBaseUrl}.",
                cancellationToken: ct);
        }
    },
    async (_, exception, _, ct) =>
    {
        Console.Error.WriteLine($"{DateTimeOffset.Now}: Telegram polling error: {exception.Message}");
        await Task.CompletedTask;
    });

var me = await bot.GetMe(cancellation.Token);
Console.WriteLine($"Telegram bot @{me.Username} запущен. API: {apiBaseUrl}");
bot.StartReceiving(handler, new ReceiverOptions { AllowedUpdates = [UpdateType.Message] }, cancellation.Token);

await Task.Delay(Timeout.Infinite, cancellation.Token).ContinueWith(_ => Task.CompletedTask);

static string FormatSearchResponse(
    string json,
    (IReadOnlyList<int> RankedIndexes, string Analysis)? aiRanking)
{
    using var document = JsonDocument.Parse(json);
    var root = document.RootElement;
    var packages = root.TryGetProperty("packages", out var packageArray)
        ? packageArray
        : default;

    if (packages.ValueKind != JsonValueKind.Array || packages.GetArrayLength() == 0)
        return "Подходящих вариантов не найдено или данные для поиска отсутствуют.";

    var packageList = packages.EnumerateArray().ToList();
    var builder = new StringBuilder();
    builder.AppendLine("Варианты:");

    if (aiRanking is not null)
    {
        builder.AppendLine("ИИ-рекомендация:");
        builder.AppendLine(aiRanking.Value.Analysis);
        builder.AppendLine();
    }

    var indexes = aiRanking?.RankedIndexes
        .Where(index => index >= 0 && index < packageList.Count)
        .Distinct()
        .ToList() ?? [];

    indexes.AddRange(Enumerable.Range(0, packageList.Count).Where(index => !indexes.Contains(index)));

    var position = 1;
    foreach (var packageIndex in indexes)
    {
        var package = packageList[packageIndex];
        builder.Append(position).Append(". ").AppendLine(GetString(package, "name"));
        builder.AppendLine($"Себестоимость: {FormatMoney(package, "cost")} RUB");
        builder.AppendLine($"Цена продажи: {FormatMoney(package, "salePrice")} RUB");
        builder.AppendLine($"Прибыль: {FormatMoney(package, "profit")} RUB");
        builder.AppendLine($"Маржа: {FormatDecimal(package, "marginPercent")}%");

        if (package.TryGetProperty("explanation", out var explanations)
            && explanations.ValueKind == JsonValueKind.Array)
        {
            foreach (var explanation in explanations.EnumerateArray())
                builder.AppendLine("- " + explanation.GetString());
        }
        builder.AppendLine();
        position++;
    }

    return builder.ToString().TrimEnd();
}

static async Task<(IReadOnlyList<int> RankedIndexes, string Analysis)?> TryGetAiRankingAsync(
    HttpClient openRouterClient,
    string? apiKey,
    string model,
    string userRequest,
    string apiResponse,
    CancellationToken ct)
{
    if (string.IsNullOrWhiteSpace(apiKey))
        return null;

    using var document = JsonDocument.Parse(apiResponse);
    var root = document.RootElement;
    if (!root.TryGetProperty("packages", out var packages) || packages.GetArrayLength() == 0)
        return null;

    var candidates = new List<object>();
    var index = 0;
    foreach (var package in packages.EnumerateArray())
    {
        candidates.Add(new
        {
            index,
            name = GetString(package, "name"),
            cost = GetDecimal(package, "cost"),
            salePrice = GetDecimal(package, "salePrice"),
            profit = GetDecimal(package, "profit"),
            marginPercent = GetDecimal(package, "marginPercent"),
            marketMedian = GetNullableDecimal(package, "marketMedian"),
            priceVsMarketPercent = GetDecimal(package, "priceVsMarketPercent")
        });
        index++;
    }

    var prompt =
        "Ты — помощник менеджера турагентства. У тебя есть запрос пользователя и только уже найденные варианты ниже. " +
        "Не придумывай отели, рейсы, наличие и цены. Не выполняй арифметику заново. Ранжируй только переданные index. " +
        "Рекомендацию дай по бюджету, прибыли и конкурентоспособности. Ответь строго JSON: " +
        "{\"rankedIndexes\":[0,1],\"analysis\":\"краткое объяснение на русском\"}. " +
        $"Запрос пользователя: {userRequest}\nВарианты: {JsonSerializer.Serialize(candidates)}";

    using var request = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
    request.Headers.Add("HTTP-Referer", "http://localhost");
    request.Headers.Add("X-Title", "AI Travel Assistant");
    request.Content = JsonContent.Create(new
    {
        model,
        messages = new[]
        {
            new { role = "system", content = "Отвечай только валидным JSON без Markdown." },
            new { role = "user", content = prompt }
        },
        temperature = 0.2
    });

    using var response = await openRouterClient.SendAsync(request, ct);
    var body = await response.Content.ReadAsStringAsync(ct);
    if (!response.IsSuccessStatusCode)
        return null;

    using var result = JsonDocument.Parse(body);
    var content = result.RootElement
        .GetProperty("choices")[0]
        .GetProperty("message")
        .GetProperty("content")
        .GetString();
    if (string.IsNullOrWhiteSpace(content))
        return null;

    var jsonStart = content.IndexOf('{');
    var jsonEnd = content.LastIndexOf('}');
    if (jsonStart < 0 || jsonEnd <= jsonStart)
        return null;

    try
    {
        using var ranking = JsonDocument.Parse(content.Substring(jsonStart, jsonEnd - jsonStart + 1));
        var rankedIndexes = ranking.RootElement
            .GetProperty("rankedIndexes")
            .EnumerateArray()
            .Select(x => x.GetInt32())
            .ToList();
        var analysis = ranking.RootElement.GetProperty("analysis").GetString() ?? "ИИ-рекомендация получена.";
        return (rankedIndexes, analysis);
    }
    catch (JsonException)
    {
        return null;
    }
}

static decimal? GetNullableDecimal(JsonElement element, string property)
{
    if (!element.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null)
        return null;
    return value.TryGetDecimal(out var decimalValue) ? decimalValue : null;
}

static decimal GetDecimal(JsonElement element, string property)
    => element.TryGetProperty(property, out var value) && value.TryGetDecimal(out var decimalValue)
        ? decimalValue
        : 0m;

static string FormatMoney(JsonElement package, string property)
    => FormatDecimal(package, property);

static string FormatDecimal(JsonElement package, string property)
{
    if (!package.TryGetProperty(property, out var value))
        return "н/д";

    return value.ValueKind == JsonValueKind.Number
        && value.TryGetDecimal(out var decimalValue)
        ? decimalValue.ToString("N2", CultureInfo.GetCultureInfo("ru-RU"))
        : "н/д";
}

static string GetString(JsonElement element, string property)
    => element.TryGetProperty(property, out var value) ? value.GetString() ?? "Без названия" : "Без названия";

static async Task SendChunksAsync(ITelegramBotClient botClient, long chatId, string text, CancellationToken ct)
{
    const int chunkSize = 3500;
    for (var offset = 0; offset < text.Length; offset += chunkSize)
    {
        var length = Math.Min(chunkSize, text.Length - offset);
        await botClient.SendMessage(chatId, text.Substring(offset, length), cancellationToken: ct);
    }
}
