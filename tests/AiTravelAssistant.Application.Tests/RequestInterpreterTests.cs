using AiTravelAssistant.Application;

namespace AiTravelAssistant.Application.Tests;

public sealed class RequestInterpreterTests
{
    [Fact]
    public void Interprets_demo_request()
    {
        var interpreter = new RuleBasedRequestInterpreter();

        var result = interpreter.Interpret(
            "Клиент: семья из трёх человек, Турция, 7 ночей, июль, бюджет до 250 000 рублей, отель 4 звезды, питание All Inclusive.");

        Assert.Equal("Turkey", result.Destination);
        Assert.Equal(3, result.Travelers);
        Assert.Equal(7, result.Nights);
        Assert.Equal(250_000m, result.MaxBudgetRub);
        Assert.Equal(4, result.HotelCategory);
        Assert.Equal("AI", result.MealPlan);
        Assert.Equal("Turkey", result.Destination);
        Assert.Empty(result.MissingFields);
    }
}
