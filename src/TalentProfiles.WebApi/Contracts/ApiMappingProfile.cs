using AutoMapper;
using TalentProfiles.Application.InterviewNotes.Commands.AddInterviewComment;
using TalentProfiles.Application.InterviewNotes.Commands.UpdateInterviewNote;
using TalentProfiles.Application.Resumes.Commands.AddResumeSkill;
using TalentProfiles.Application.Resumes.Commands.UpdateResume;

namespace TalentProfiles.WebApi.Contracts;

/// <summary>
/// AutoMapper на рівні Presentation: тіло HTTP-запиту → команда MediatR. Id (з маршруту) і ExpectedVersion
/// (з If-Match) у тілі відсутні, їх контролер додає через <c>with { … }</c>.
/// </summary>
public sealed class ApiMappingProfile : Profile
{
    public ApiMappingProfile()
    {
        CreateMap<UpdateResumeRequest, UpdateResumeCommand>()
            .ForMember(d => d.Id, o => o.Ignore())
            .ForMember(d => d.ExpectedVersion, o => o.Ignore());

        CreateMap<AddSkillRequest, AddResumeSkillCommand>()
            .ForMember(d => d.ResumeId, o => o.Ignore())
            .ForMember(d => d.ExpectedVersion, o => o.Ignore());

        CreateMap<UpdateInterviewNoteRequest, UpdateInterviewNoteCommand>()
            .ForMember(d => d.Id, o => o.Ignore())
            .ForMember(d => d.ExpectedVersion, o => o.Ignore());

        CreateMap<AddCommentRequest, AddInterviewCommentCommand>()
            .ForMember(d => d.NoteId, o => o.Ignore())
            .ForMember(d => d.ExpectedVersion, o => o.Ignore());
    }
}
