using System.Net;
using System.Net.Http.Headers;
using Fiit.Api.Services;
using Fiit.Contracts;

namespace Fiit.Api.Tests.Integration;

/// <summary>С-5.2: ноутбук Jupyter (.ipynb) сдаётся как PDF — проверяется формат и антивирус; проверка уходит студенту без файла.</summary>
[Collection(ApiCollection.Name)]
public class NotebookSubmissionTests(ApiFactory factory)
{
    private static readonly byte[] Notebook = """
        {"nbformat": 4, "nbformat_minor": 5, "metadata": {},
         "cells": [{"cell_type": "markdown", "metadata": {}, "source": ["# Решение"]},
                   {"cell_type": "code", "metadata": {}, "execution_count": 1, "source": ["print(42)"],
                    "outputs": [{"output_type": "stream", "name": "stdout", "text": ["42\n"]}]}]}
        """u8.ToArray();

    [Fact]
    public async Task Notebook_is_accepted_reviewed_and_sent_without_file()
    {
        var (teacher, bot, tgId, studentId, hwId) = await StudentWithHomeworkAsync();

        // Telegram не знает тип .ipynb — приходит octet-stream; формат определяется по содержимому
        var submit = SubmitRawAsync(bot, tgId, hwId, Notebook, "solution.ipynb", "application/octet-stream");
        Assert.Equal(1, (await submit.Ok<BotSubmitResponse>()).Version);

        var context = await teacher.Get<ReviewContextDto>($"/api/homeworks/{hwId}/students/{studentId}/review");
        var submission = context.Submissions.Single();
        Assert.True(submission.IsNotebook);
        Assert.Equal("solution.ipynb", submission.FileName);

        var file = await teacher.GetAsync($"/api/submissions/{submission.Id}/file");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal(NotebookSafety.ContentType, file.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Notebook, await file.Content.ReadAsByteArrayAsync());

        await Scenario.DrainAsync(bot, tgId);
        await teacher.Put($"/api/submissions/{submission.Id}/review", new SaveReviewRequest("[]", "Хорошо", [], 5)).Ok<ReviewDto>();
        var sent = await teacher.PostAsync($"/api/submissions/{submission.Id}/review/send", null).Ok<ReviewDto>();
        Assert.NotNull(sent.SentAt);

        var notice = (await Scenario.DrainAsync(bot, tgId)).Single();
        Assert.Equal(NotificationKind.ReviewSent, notice.Kind);
        Assert.Contains("Оценка: 5", notice.Text);
        Assert.Contains("Комментарий: Хорошо", notice.Text);
        Assert.False(notice.HasFile);
        Assert.Equal(HttpStatusCode.NotFound, (await teacher.GetAsync($"/api/submissions/{submission.Id}/reviewed-file")).StatusCode);

        // PDF после ноутбука — обычная следующая версия
        Assert.Equal(2, (await Scenario.SubmitAsync(bot, tgId, hwId)).Version);
        var versions = (await teacher.Get<ReviewContextDto>($"/api/homeworks/{hwId}/students/{studentId}/review")).Submissions;
        Assert.False(versions.Single(s => s.Version == 2).IsNotebook);
    }

    [Theory]
    [InlineData("{\"cells\": [] , ", "solution.ipynb")] // обрезанный JSON
    [InlineData("{\"nbformat\": 3, \"worksheets\": []}", "old.ipynb")] // старый формат
    [InlineData("{\"nbformat\": 4}", "empty.ipynb")] // нет cells
    [InlineData("[1, 2, 3]", "list.ipynb")]
    public async Task Broken_notebook_is_rejected(string content, string name)
    {
        var (_, bot, tgId, _, hwId) = await StudentWithHomeworkAsync();

        var response = await SubmitRawAsync(bot, tgId, hwId, System.Text.Encoding.UTF8.GetBytes(content), name, "application/x-ipynb+json");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ErrorCodes.InvalidNotebook, await response.ErrorCode());
        Assert.Empty((await bot.Get<BotHomeworkDto>($"/api/bot/students/{tgId}/homeworks/{hwId}")).Versions);
    }

    [Fact]
    public async Task Other_files_are_rejected_and_notebook_goes_through_antivirus()
    {
        var (_, bot, tgId, _, hwId) = await StudentWithHomeworkAsync();

        var text = await SubmitRawAsync(bot, tgId, hwId, "просто текст"u8.ToArray(), "notes.txt", "text/plain");
        Assert.Equal(ErrorCodes.NotPdf, await text.ErrorCode());
        var notUtf8 = await SubmitRawAsync(bot, tgId, hwId, [(byte)'{', 0xff, 0xfe, (byte)'}'], "bad.ipynb", "application/octet-stream");
        Assert.Equal(ErrorCodes.InvalidNotebook, await notUtf8.ErrorCode());

        try
        {
            factory.Scanner.Verdict = _ => new ScanResult(false, "Win.Test.EICAR_HDB-1");
            var infected = await SubmitRawAsync(bot, tgId, hwId, Notebook, "solution.ipynb", "application/x-ipynb+json");
            Assert.Equal(ErrorCodes.PdfInfected, await infected.ErrorCode());
        }
        finally
        {
            factory.Scanner.Verdict = _ => new ScanResult(true);
        }
        Assert.Empty((await bot.Get<BotHomeworkDto>($"/api/bot/students/{tgId}/homeworks/{hwId}")).Versions);
    }

    private async Task<(HttpClient Teacher, HttpClient Bot, long TgId, int StudentId, int HomeworkId)> StudentWithHomeworkAsync()
    {
        var (teacher, _, _) = await factory.TeacherAsync();
        var bot = factory.Bot();
        var subject = await Scenario.SubjectAsync(teacher);
        var course = await Scenario.CourseAsync(teacher, subject.Id);
        var invite = await Scenario.InviteAsync(teacher, subject.Id, course.Id);
        var (tgId, studentId) = await Scenario.ApprovedStudentAsync(teacher, bot, invite, course.Id);
        var hw = await Scenario.PublishedHomeworkAsync(teacher, Scenario.Homework(subject.Id, [course.Id]));
        return (teacher, bot, tgId, studentId, hw.Id);
    }

    private static async Task<HttpResponseMessage> SubmitRawAsync(HttpClient bot, long tgId, int homeworkId, byte[] bytes, string name, string contentType)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Add(file, "file", name);
        return await bot.PostAsync($"/api/bot/students/{tgId}/homeworks/{homeworkId}/submissions", content);
    }
}
