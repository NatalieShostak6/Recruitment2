using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;
using Recruitment.Domain.Exceptions;
using Recruitment.Domain.Models;
using Recruitment.Tests.Support;

namespace Recruitment.Tests.Unit;

public class CandidateServiceTests
{
    private readonly FakeUnitOfWork _uow = new();
    private readonly CandidateService _service;

    public CandidateServiceTests()
    {
        _service = new CandidateService(_uow, TestMapper.Create(), NullLogger<CandidateService>.Instance);
    }

    [Fact]
    public async Task Create_with_existing_email_is_a_conflict_and_nothing_is_inserted()
    {
        _uow.CandidatesMock.Setup(r => r.EmailExistsAsync("olena@example.com", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await Assert.ThrowsAsync<BusinessConflictException>(() => _service.CreateAsync(
            new CreateCandidateDto { Email = "olena@example.com", FullName = "Olena", Source = "Website" },
            CancellationToken.None));

        _uow.CandidatesMock.Verify(r => r.AddAsync(It.IsAny<Candidate>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(1, _uow.Rollbacks);
    }

    [Fact]
    public async Task Create_inserts_candidate_and_profile_in_one_transaction()
    {
        _uow.CandidatesMock.Setup(r => r.EmailExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _uow.CandidatesMock.Setup(r => r.AddAsync(It.Is<Candidate>(c => c.FullName == "Sean O'Brien"), It.IsAny<CancellationToken>())).ReturnsAsync(10);
        _uow.CandidatesMock.Setup(r => r.AddProfileAsync(It.Is<CandidateProfile>(p => p.CandidateId == 10 && p.Currency == "EUR"), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _uow.CandidatesMock.Setup(r => r.GetWithProfileAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Candidate { Id = 10, FullName = "Sean O'Brien" });

        var dto = await _service.CreateAsync(new CreateCandidateDto
        {
            Email = "sean@example.com", FullName = "Sean O'Brien", Source = "LinkedIn",
            Profile = new CandidateProfileInputDto { Currency = "EUR" }
        }, CancellationToken.None);

        Assert.Equal(10, dto.Id);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task Update_with_stale_row_version_is_a_conflict()
    {
        _uow.CandidatesMock.Setup(r => r.GetWithProfileAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Candidate { Id = 1, FullName = "Old" });
        _uow.CandidatesMock.Setup(r => r.UpdateAsync(It.IsAny<Candidate>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var ex = await Assert.ThrowsAsync<BusinessConflictException>(() => _service.UpdateAsync(1,
            new UpdateCandidateDto { FullName = "New", Source = "Website", RowVersion = "AAAAAAAAB9E=" },
            CancellationToken.None));

        Assert.Equal("concurrency_conflict", ex.ErrorCode);
    }

    [Fact]
    public async Task Update_with_malformed_row_version_is_a_validation_error()
    {
        await Assert.ThrowsAsync<ValidationException>(() => _service.UpdateAsync(1,
            new UpdateCandidateDto { FullName = "New", Source = "Website", RowVersion = "not-base64" },
            CancellationToken.None));
    }
}
