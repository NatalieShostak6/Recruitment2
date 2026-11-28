using Recruitment.Bll.Dtos;
using Recruitment.Domain.Models;
using Recruitment.Tests.Support;

namespace Recruitment.Tests.Unit;

public class MappingTests
{
    [Fact]
    public void AutoMapper_configuration_is_valid() =>
        TestMapper.CreateConfiguration().AssertConfigurationIsValid();

    [Fact]
    public void Candidate_row_version_is_mapped_to_base64()
    {
        var dto = TestMapper.Create().Map<CandidateDto>(new Candidate
        {
            Id = 1, Email = "a@b.com", FullName = "Test", RowVersion = [0, 0, 0, 0, 0, 0, 7, 209]
        });

        Assert.Equal("AAAAAAAAB9E=", dto.RowVersion);
    }

    [Fact]
    public void Offer_start_date_is_mapped_to_DateOnly()
    {
        var dto = TestMapper.Create().Map<OfferDto>(new Offer { StartDate = new DateTime(2027, 2, 1) });

        Assert.Equal(new DateOnly(2027, 2, 1), dto.StartDate);
    }
}
