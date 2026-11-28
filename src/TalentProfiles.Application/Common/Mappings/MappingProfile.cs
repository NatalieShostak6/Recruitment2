using TalentProfiles.Application.InterviewNotes;
using TalentProfiles.Application.Resumes;

namespace TalentProfiles.Application.Common.Mappings;

/// <summary>
/// AutoMapper: доменні сутності й Value Objects → DTO. Тут обробляються BSON-типи (ObjectId → string),
/// Value Objects (Email → рядок, InterviewScores → словник + total), вкладені документи й масиви.
/// Використовується командами, що повертають оновлений документ. Запити читання проєктують у DTO
/// прямо в MongoDB (IResumeQueries), тож сутність для них не завантажується.
/// </summary>
public sealed class MappingProfile : Profile
{
    public MappingProfile()
    {
        CreateMap<Skill, SkillDto>();
        CreateMap<ContactInfo, ContactDto>()
            .ForMember(d => d.Links, o => o.MapFrom(s => s.Links.ToDictionary(l => l.Key, l => l.Value)));

        CreateMap<Resume, ResumeDto>()
            .ForMember(d => d.Id, o => o.MapFrom(s => s.Id.ToString()))
            .ForMember(d => d.CandidateEmail, o => o.MapFrom(s => s.CandidateEmail == null ? null : s.CandidateEmail.Value))
            .ForMember(d => d.AdditionalSections, o => o.MapFrom(s => AdditionalDataConverter.ToPlain(s.AdditionalData)));

        CreateMap<Resume, ResumeSummaryDto>()
            .ForMember(d => d.Id, o => o.MapFrom(s => s.Id.ToString()));

        CreateMap<Interviewer, InterviewerDto>();
        CreateMap<Comment, CommentDto>();

        CreateMap<InterviewNote, InterviewNoteDto>()
            .ForMember(d => d.Id, o => o.MapFrom(s => s.Id.ToString()))
            .ForMember(d => d.ResumeId, o => o.MapFrom(s => s.ResumeId.ToString()))
            .ForMember(d => d.Scores, o => o.MapFrom(s => s.Scores.Criteria.ToDictionary(c => c.Key, c => c.Value)))
            .ForMember(d => d.TotalScore, o => o.MapFrom(s => s.Scores.Total))
            .ForMember(d => d.AdditionalSections, o => o.MapFrom(s => AdditionalDataConverter.ToPlain(s.AdditionalData)));

        CreateMap<InterviewNote, InterviewNoteSummaryDto>()
            .ForMember(d => d.Id, o => o.MapFrom(s => s.Id.ToString()))
            .ForMember(d => d.ResumeId, o => o.MapFrom(s => s.ResumeId.ToString()))
            .ForMember(d => d.InterviewerName, o => o.MapFrom(s => s.Interviewer.DisplayName))
            .ForMember(d => d.TotalScore, o => o.MapFrom(s => s.Scores.Total))
            .ForMember(d => d.CommentsCount, o => o.MapFrom(s => s.Comments.Count));
    }
}
