using Hiring.Grpc;
using Recruitment.Bll.Dtos;
using Recruitment.Grpc.Common;

namespace Recruitment.Api.GrpcServices;

/// <summary>
/// DTO BLL → повідомлення protobuf. Статуси в Hiring — рядки (як у CHECK-обмеженнях БД), у контракті — enum:
/// клієнт не може отримати (і не мусить розбирати) довільний рядок. <c>null</c> → поле не задано.
/// </summary>
internal static class HiringGrpcMapping
{
    public static Application ToProto(ApplicationDetailsDto dto)
    {
        var application = new Application
        {
            Id = dto.Id,
            CandidateId = dto.CandidateId,
            VacancyId = dto.VacancyId,
            VacancyTitle = dto.VacancyTitle,
            CompanyName = dto.CompanyName,
            Status = ProtoEnum.Parse<ApplicationStatus>(dto.Status),
            AppliedAt = ProtoTime.ToTimestamp(dto.AppliedAt),
            ClosedAt = ProtoTime.ToTimestamp(dto.ClosedAt),
            History = { dto.History.Select(ToProto) },
            Offer = dto.Offer is { } offer ? ToProto(offer) : null,
        };

        if (dto.Score is { } score)
        {
            application.Score = score;
        }

        return application;
    }

    public static Candidate ToProto(CandidateDto dto)
    {
        var candidate = new Candidate
        {
            Id = dto.Id,
            Email = dto.Email,
            FullName = dto.FullName,
            Source = ProtoEnum.Parse<CandidateSource>(dto.Source),
        };

        if (dto.Phone is not null)
        {
            candidate.Phone = dto.Phone;
        }

        if (dto.Profile is { } profile)
        {
            candidate.Profile = new CandidateProfile
            {
                ExpectedSalary = DecimalValue.FromDecimal(profile.ExpectedSalary),
                Currency = profile.Currency,
                ReadyToRelocate = profile.ReadyToRelocate,
                NoticePeriodDays = profile.NoticePeriodDays,
            };
            if (profile.Headline is not null)
            {
                candidate.Profile.Headline = profile.Headline;
            }

            if (profile.LinkedInUrl is not null)
            {
                candidate.Profile.LinkedInUrl = profile.LinkedInUrl;
            }
        }

        return candidate;
    }

    public static ApplicationSummary ToProto(ApplicationBoardItemDto dto)
    {
        var summary = new ApplicationSummary
        {
            ApplicationId = dto.ApplicationId,
            CandidateId = dto.CandidateId,
            CandidateName = dto.CandidateName,
            VacancyId = dto.VacancyId,
            Status = ProtoEnum.Parse<ApplicationStatus>(dto.Status),
            AppliedAt = ProtoTime.ToTimestamp(dto.AppliedAt),
            OfferSalary = DecimalValue.FromDecimal(dto.OfferSalary),
            OfferStatus = ProtoEnum.Parse<OfferStatus>(dto.OfferStatus),
        };

        if (dto.Score is { } score)
        {
            summary.Score = score;
        }

        return summary;
    }

    private static StageChange ToProto(StageHistoryDto dto)
    {
        var change = new StageChange
        {
            FromStatus = ProtoEnum.Parse<ApplicationStatus>(dto.FromStatus),
            ToStatus = ProtoEnum.Parse<ApplicationStatus>(dto.ToStatus),
            ChangedAt = ProtoTime.ToTimestamp(dto.ChangedAt),
        };

        if (dto.ChangedBy is not null)
        {
            change.ChangedBy = dto.ChangedBy;
        }

        if (dto.Note is not null)
        {
            change.Note = dto.Note;
        }

        return change;
    }

    private static Offer ToProto(OfferDto dto) => new()
    {
        Salary = DecimalValue.FromDecimal(dto.Salary),
        Currency = dto.Currency,
        StartDate = DateValue.FromDateOnly(dto.StartDate),
        Status = ProtoEnum.Parse<OfferStatus>(dto.Status),
        SentAt = ProtoTime.ToTimestamp(dto.SentAt),
        RespondedAt = ProtoTime.ToTimestamp(dto.RespondedAt),
    };
}
