using System.Security.Claims;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Chat;
using AmanAI.Api.Features.Medications;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AmanAI.UnitTests;

/// <summary>
/// Regression tests for children added to a tracked parent's collection. Entity sets Id from
/// Guid.CreateVersion7(), so adding a child that way made EF update a row that did not exist:
/// sending a chat message and updating a medication's reminders both returned 500.
/// </summary>
public class ChildEntityPersistenceTests
{
    private static readonly Guid UserId = Guid.CreateVersion7();

    private static AppDbContext NewContext(string name)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(name)
            .ConfigureWarnings(warnings => warnings.Ignore(
                Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return new AppDbContext(options);
    }

    private static CurrentUser SignedInUser()
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, UserId.ToString())
        }, "Test");

        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };

        return new CurrentUser(accessor);
    }

    private static async Task<(AppDbContext Db, Guid PatientId)> SeedPatientWithCaregiverAsync(AppDbContext db)
    {
        var patient = new PatientProfile
        {
            FullName = "Test Patient",
            BirthDate = new DateOnly(1950, 1, 1),
            QrTokenHash = Guid.NewGuid().ToString("N"),
            QrTokenCipher = Guid.NewGuid().ToString("N"),
            TimeZoneId = "Africa/Cairo"
        };

        db.Patients.Add(patient);
        db.CaregiverLinks.Add(new CaregiverLink
        {
            PatientId = patient.Id,
            UserId = UserId,
            Relation = "Son",
            IsPrimary = true,
            CanManage = true
        });

        await db.SaveChangesAsync();
        return (db, patient.Id);
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    [Fact]
    public async Task Sending_a_chat_message_persists_both_turns()
    {
        await using var db = NewContext(nameof(Sending_a_chat_message_persists_both_turns));
        var (context, patientId) = await SeedPatientWithCaregiverAsync(db);

        var chat = new ChatService(
            context,
            new PatientAccessService(context, SignedInUser()),
            SignedInUser(),
            new StubHttpClientFactory(),
            Options.Create(new ChatOptions()),
            TimeProvider.System,
            NullLogger<ChatService>.Instance);

        var session = await chat.StartAsync(patientId, CancellationToken.None);
        var response = await chat.SendAsync(patientId, session.Id, "hello", CancellationToken.None);

        response.UserMessage.Content.Should().Be("hello");
        response.AssistantMessage.Content.Should().NotBeNullOrWhiteSpace();

        var stored = await context.ChatMessages
            .Where(message => message.SessionId == session.Id)
            .ToListAsync();

        stored.Should().HaveCount(3, "the system prompt plus the caregiver turn and the reply");
        stored.Should().Contain(message => message.Role == ChatRole.User && message.Content == "hello");
        stored.Should().Contain(message => message.Role == ChatRole.Assistant);
    }

    [Fact]
    public async Task Updating_a_medication_replaces_its_reminders()
    {
        await using var db = NewContext(nameof(Updating_a_medication_replaces_its_reminders));
        var (context, patientId) = await SeedPatientWithCaregiverAsync(db);

        var medications = new MedicationsService(
            context,
            new PatientAccessService(context, SignedInUser()),
            TimeProvider.System);

        var created = await medications.CreateAsync(patientId, new CreateMedicationRequest(
            "Donepezil", "5 mg", "tablet", "with food",
            new DateOnly(2026, 12, 1), null,
            new List<ReminderInput> { new("08:00") }), CancellationToken.None);

        var updated = await medications.UpdateAsync(patientId, created.Id, new UpdateMedicationRequest(
            "Donepezil", "10 mg", "tablet", "with food",
            new DateOnly(2026, 12, 1), null, true,
            new List<ReminderInput> { new("09:00"), new("21:00") },
            created.Version), CancellationToken.None);

        updated.Dose.Should().Be("10 mg");

        var reminders = await context.Reminders
            .Where(reminder => reminder.MedicationId == created.Id)
            .ToListAsync();

        reminders.Should().HaveCount(2);
        reminders.Select(reminder => reminder.TimeOfDay.ToString("HH:mm"))
            .Should().BeEquivalentTo(new[] { "09:00", "21:00" });
    }
}
