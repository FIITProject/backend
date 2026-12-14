using System.Net;
using Fiit.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Fiit.Api.Tests.Integration;

/// <summary>П-8.8: ссылка на сводную в CSV для Google Таблиц — работает без входа, перевыпуск и отключение её гасят.</summary>
[Collection(ApiCollection.Name)]
public class GradebookFeedTests(ApiFactory factory)
{
    [Fact]
    public async Task Feed_serves_gradebook_csv_without_login()
    {
        var (teacher, _, _) = await factory.TeacherAsync();
        var bot = factory.Bot();
        var subject = await Scenario.SubjectAsync(teacher);
        var course = await Scenario.CourseAsync(teacher, subject.Id, "ФТ-201");
        var invite = await Scenario.InviteAsync(teacher, subject.Id, course.Id);
        var (tgId, studentId) = await Scenario.ApprovedStudentAsync(teacher, bot, invite, course.Id, "Петрова");
        await Scenario.ApprovedStudentAsync(teacher, bot, invite, course.Id, "Сидоров");
        var hw = await Scenario.PublishedHomeworkAsync(teacher, Scenario.Homework(subject.Id, [course.Id]) with { Title = "ДЗ-1, вероятность" });
        await Scenario.SubmitAsync(bot, tgId, hw.Id);
        var context = await teacher.Get<ReviewContextDto>($"/api/homeworks/{hw.Id}/students/{studentId}/review");
        var submissionId = context.Submissions.Single().Id;
        await teacher.Put($"/api/submissions/{submissionId}/review", new SaveReviewRequest("[]", null, [], 4.5m)).Ok<ReviewDto>();
        await teacher.PostAsync($"/api/submissions/{submissionId}/review/send", null).Ok<ReviewDto>();

        var query = $"subjectId={subject.Id}&semesterYear=2026&semesterTerm=Autumn";
        Assert.Null((await teacher.Get<GradebookFeedDto>($"/api/gradebook/feed?{query}")).Token);
        var feed = await teacher.PostAsync($"/api/gradebook/feed?{query}", null).Ok<GradebookFeedDto>();
        Assert.Equal(feed.Token, (await teacher.Get<GradebookFeedDto>($"/api/gradebook/feed?{query}")).Token);

        var anonymous = factory.CreateClient();
        var response = await anonymous.GetAsync($"/api/feeds/gradebook/{feed.Token}.csv");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        var lines = (await response.Content.ReadAsStringAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Фамилия,Имя,Группа,Подгруппа,\"ДЗ-1, вероятность\",Опоздание,Итог", lines[0]);
        Assert.Equal("Петрова,Иван,ФТ-201,ФТ-201-1,4.5,,4.5", lines[1]);
        Assert.Equal("Сидоров,Иван,ФТ-201,ФТ-201-1,не сдано,,", lines[2]);

        // Перевыпуск: старая ссылка сразу перестаёт работать, новая работает
        var reissued = await teacher.PostAsync($"/api/gradebook/feed?{query}", null).Ok<GradebookFeedDto>();
        Assert.NotEqual(feed.Token, reissued.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/feeds/gradebook/{feed.Token}.csv")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/feeds/gradebook/{reissued.Token}.csv")).StatusCode);

        // Отключение
        await teacher.DeleteAsync($"/api/gradebook/feed?{query}").Ok();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/feeds/gradebook/{reissued.Token}.csv")).StatusCode);
        Assert.Null((await teacher.Get<GradebookFeedDto>($"/api/gradebook/feed?{query}")).Token);
    }

    [Fact]
    public async Task Feed_needs_own_courses_and_dies_with_disabled_owner()
    {
        var (teacher, teacherId, _) = await factory.TeacherAsync();
        var (stranger, _, _) = await factory.TeacherAsync();
        var subject = await Scenario.SubjectAsync(teacher);
        await Scenario.CourseAsync(teacher, subject.Id);
        var query = $"subjectId={subject.Id}&semesterYear=2026&semesterTerm=Autumn";

        // У чужого преподавателя нет курсов по предмету — ссылку не выпустить
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/gradebook/feed?{query}", null)).StatusCode);

        var feed = await teacher.PostAsync($"/api/gradebook/feed?{query}", null).Ok<GradebookFeedDto>();
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/feeds/gradebook/{feed.Token}.csv")).StatusCode);

        await factory.WithDb(db => db.Teachers.Where(t => t.Id == teacherId).ExecuteUpdateAsync(s => s.SetProperty(t => t.DisabledAt, DateTimeOffset.UtcNow)));
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/feeds/gradebook/{feed.Token}.csv")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/feeds/gradebook/nope.csv")).StatusCode);
    }
}
