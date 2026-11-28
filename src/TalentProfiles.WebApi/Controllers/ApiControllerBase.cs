using MediatR;
using Microsoft.AspNetCore.Mvc;
using TalentProfiles.WebApi.Http;

namespace TalentProfiles.WebApi.Controllers;

/// <summary>
/// Базовий контролер: доступ до <see cref="ISender"/> (MediatR) і робота з ETag.
/// Контролери лише перетворюють HTTP на команди/запити й назад. Бізнес-логіки, репозиторіїв і MongoDB тут немає.
/// </summary>
[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    private ISender? _sender;

    protected ISender Sender => _sender ??= HttpContext.RequestServices.GetRequiredService<ISender>();

    protected void SetETag(int version) => Response.Headers.ETag = ETags.Format(version);

    protected static int? ExpectedVersion(string? ifMatch) => ETags.ParseIfMatch(ifMatch);
}
