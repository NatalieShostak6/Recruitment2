using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;

namespace Recruitment.Tests.Support;

public static class TestMapper
{
    public static MapperConfiguration CreateConfiguration() =>
        new(cfg => cfg.AddMaps(typeof(Recruitment.Bll.DependencyInjection).Assembly), NullLoggerFactory.Instance);

    public static IMapper Create() => CreateConfiguration().CreateMapper();
}
