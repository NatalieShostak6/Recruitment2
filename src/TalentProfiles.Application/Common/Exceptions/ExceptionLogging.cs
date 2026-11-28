namespace TalentProfiles.Application.Common.Exceptions;

/// <summary>
/// Кожен виняток логується один раз, і там, де про нього відомо найбільше. Pipeline MediatR знає назву
/// й тіло запиту, тому позначає записані винятки. Глобальний обробник у WebApi бачить позначку й не дублює запис.
/// </summary>
public static class ExceptionLogging
{
    private const string Key = "TalentProfiles.Logged";

    public static void MarkLogged(Exception exception) => exception.Data[Key] = true;

    public static bool IsLogged(Exception exception) => exception.Data[Key] is true;

    /// <summary>Очікувані винятки — наслідок некоректного запиту, а не збою: 4xx, без stack trace у логах.</summary>
    public static bool IsExpected(Exception exception) =>
        exception is ValidationException or NotFoundException or DomainException or ConflictException;
}
