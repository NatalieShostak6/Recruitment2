using MongoDB.Bson;
using TalentProfiles.Domain.Entities;
using TalentProfiles.Domain.Enums;
using TalentProfiles.Domain.Exceptions;
using TalentProfiles.Domain.ValueObjects;
using TalentProfiles.Tests.Support;

namespace TalentProfiles.Tests.Unit;

/// <summary>
/// Доменний шар: інваріанти перевіряються в конструкторах і методах, без жодного звернення до БД
/// (Domain навіть не має посилання на MongoDB.Driver).
/// </summary>
public class DomainTests
{
    private static InterviewScores Scores(params (string Name, double Score)[] criteria) =>
        new(criteria.ToDictionary(c => c.Name, c => c.Score));

    // --- Контрольна точка Частини 2: «створення з Rating = 10 кидає DomainException без звернення до БД» ---

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void Note_with_round_out_of_range_throws_DomainException(int round)
    {
        var ex = Assert.Throws<DomainException>(() => TestData.Note(round: round));
        Assert.Contains("Round must be between 1 and 10", ex.Message);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10.5)]
    [InlineData(15)]
    public void Score_out_of_range_throws_DomainException(double score)
    {
        var ex = Assert.Throws<DomainException>(() => Scores(("technical", score)));
        Assert.Contains("between 0 and 10", ex.Message);
    }

    [Fact]
    public void Total_is_the_average_rounded_to_one_decimal_as_in_lab01_data()
    {
        Assert.Equal(8.7, Scores(("technical", 9), ("communication", 8), ("culture", 9)).Total);
        Assert.Equal(7.5, Scores(("technical", 8), ("communication", 7)).Total);
        Assert.Equal(9, Scores(("motivation", 9), ("culture", 9)).Total);
    }

    [Theory]
    [InlineData("total")]
    [InlineData("Technical")]
    [InlineData("tech nical")]
    [InlineData("x")]
    public void Score_criterion_must_be_a_camelCase_word_and_not_total(string criterion) =>
        Assert.Throws<DomainException>(() => Scores((criterion, 5)));

    [Fact]
    public void StrongHire_requires_total_of_at_least_8_and_a_rejected_reassessment_changes_nothing()
    {
        var note = TestData.Note();
        var scoresBefore = note.Scores;

        var ex = Assert.Throws<DomainException>(() =>
            note.Reassess(2, InterviewStage.Final, Scores(("technical", 6)), Recommendation.StrongHire));

        Assert.Contains("StrongHire requires", ex.Message);
        // Сутність не лишилась напівзміненою: правила перевіряються до зміни стану.
        Assert.Equal((1, InterviewStage.Technical, Recommendation.Hire), (note.Round, note.Stage, note.Recommendation));
        Assert.Same(scoresBefore, note.Scores);
        Assert.Null(note.UpdatedAt);
    }

    [Fact]
    public void Reassess_and_AddComment_update_state_and_touch_UpdatedAt()
    {
        var note = TestData.Note();
        Assert.Null(note.UpdatedAt);

        note.Reassess(2, InterviewStage.Final, Scores(("technical", 9), ("culture", 9)), Recommendation.StrongHire);
        note.AddComment("Ірина", "Готова до офферу");

        Assert.Equal(2, note.Round);
        Assert.Equal(9, note.Scores.Total);
        Assert.Single(note.Comments);
        Assert.NotNull(note.UpdatedAt);
    }

    [Theory]
    [InlineData("", "text")]
    [InlineData("author", "  ")]
    public void Comment_requires_author_and_text(string author, string text) =>
        Assert.Throws<DomainException>(() => TestData.Note().AddComment(author, text));

    [Fact]
    public void Note_requires_resume_reference() =>
        Assert.Throws<DomainException>(() => TestData.Note(resumeId: ObjectId.Empty));

    [Fact]
    public void Resume_requires_positive_candidate_and_at_least_one_skill()
    {
        Assert.Throws<DomainException>(() => TestData.Resume(candidateId: 0));
        Assert.Throws<DomainException>(() =>
            new Resume(1, "Name", CandidateSource.Website, Array.Empty<Skill>()));
    }

    [Fact]
    public void Resume_rejects_duplicate_skills_case_insensitively()
    {
        Assert.Throws<DomainException>(() => TestData.Resume(1, "C#", "c#"));

        var resume = TestData.Resume(1, "C#");
        var ex = Assert.Throws<DomainException>(() => resume.AddSkill(new Skill(" c# ")));
        Assert.Contains("already listed", ex.Message);
    }

    [Fact]
    public void Removing_the_last_skill_is_forbidden()
    {
        var resume = TestData.Resume(1, "C#");

        Assert.Throws<DomainException>(() => resume.RemoveSkill("C#"));
        Assert.Throws<DomainException>(() => resume.RemoveSkill("Rust"));
        Assert.Single(resume.Skills);
    }

    [Fact]
    public void Rejected_profile_update_changes_nothing()
    {
        var resume = TestData.Resume();
        var tooManyTags = Enumerable.Range(1, Resume.MaxTags + 1).Select(i => $"tag{i}");

        Assert.Throws<DomainException>(() => resume.UpdateProfile("New Name", null, "New headline", null, null, tooManyTags));

        Assert.Equal(("Test Candidate", "Developer"), (resume.CandidateFullName, resume.Headline));
        Assert.Equal(["dotnet"], resume.Tags);
    }

    [Fact]
    public void Tags_are_lowercase_and_distinct()
    {
        var resume = TestData.Resume();
        resume.UpdateProfile("Name", null, null, null, null, ["DotNet", "dotnet", " Backend "]);

        Assert.Equal(["dotnet", "backend"], resume.Tags);
        Assert.NotNull(resume.UpdatedAt);
    }

    [Fact]
    public void Collections_are_exposed_read_only()
    {
        var resume = TestData.Resume();
        Assert.False(resume.Skills is List<Skill>);
        Assert.Throws<NotSupportedException>(() => ((ICollection<Skill>)resume.Skills).Add(new Skill("Go")));
    }

    [Fact]
    public void Value_objects_are_equal_by_value()
    {
        Assert.Equal(new Interviewer("u-1", "Taras", "Lead"), new Interviewer("u-1", "Taras", "Lead"));
        Assert.NotEqual(new Interviewer("u-1", "Taras", "Lead"), new Interviewer("u-1", "Taras", null));
        Assert.True(new Email("A@Example.com") == new Email("a@example.com"));
        Assert.Equal(new Skill("C#", 3, SkillLevel.Expert).GetHashCode(), new Skill("c#", 3, SkillLevel.Expert).GetHashCode());
        Assert.Equal(Scores(("alpha", 1), ("beta", 2)), Scores(("beta", 2), ("alpha", 1))); // порядок критеріїв не важливий
        Assert.False(new Email("a@example.com").Equals(new Skill("a@example.com")));
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("")]
    public void Email_is_validated(string value) => Assert.Throws<DomainException>(() => new Email(value));

    [Fact]
    public void Contact_is_validated()
    {
        Assert.Throws<DomainException>(() => new ContactInfo("12", null));
        Assert.Throws<DomainException>(() => new ContactInfo(null, null));
        Assert.Throws<DomainException>(() =>
            new ContactInfo(null, null, new Dictionary<string, string> { ["site"] = "ftp://example.com" }));

        var contact = new ContactInfo(null, "Одеса", new Dictionary<string, string> { ["behance"] = "https://behance.net/x" });
        Assert.Equal("https://behance.net/x", contact.Links["behance"]);
    }

    [Fact]
    public void Version_is_bumped_only_explicitly()
    {
        var note = TestData.Note();
        note.AddComment("a", "b");
        Assert.Equal(0, note.Version); // версію змінює репозиторій у момент збереження

        note.BumpVersion();
        Assert.Equal(1, note.Version);
    }
}
