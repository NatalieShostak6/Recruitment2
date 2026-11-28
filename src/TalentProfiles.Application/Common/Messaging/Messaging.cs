namespace TalentProfiles.Application.Common.Messaging;

// CQRS-маркери поверх MediatR. Pipeline behaviors обробляють їх однаково, але тип одразу показує намір:
// команда змінює стан і йде через репозиторій (IResumeRepository), запит лише читає через IResumeQueries.

/// <summary>Команда без результату (видалення).</summary>
public interface ICommand : IRequest;

/// <summary>Команда, що змінює стан і повертає результат (Id створеного документа, оновлений DTO).</summary>
public interface ICommand<out TResponse> : IRequest<TResponse>;

/// <summary>Запит лише на читання.</summary>
public interface IQuery<out TResponse> : IRequest<TResponse>;

/// <summary>
/// Запит містить персональні дані (email, телефон кандидата): LoggingBehavior пише лише його назву, без тіла.
/// </summary>
public interface IContainsPersonalData;
