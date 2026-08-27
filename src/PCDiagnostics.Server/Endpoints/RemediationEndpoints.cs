using Microsoft.EntityFrameworkCore;
using PCDiagnostics.Server.Data;

namespace PCDiagnostics.Server.Endpoints;

public static class RemediationEndpoints
{
    public static void MapRemediationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/machines/pending-actions", async (HttpRequest request, ApplicationDbContext db) =>
        {
            var machine = await MachineAuth.AuthenticateAsync(request, db);
            if (machine is null)
                return Results.Unauthorized();

            var pending = await db.RemediationActions
                .Where(r => r.MachineId == machine.Id && r.Status == RemediationStatus.Pending)
                .Select(r => new PendingActionDto { Id = r.Id, ActionType = r.ActionType })
                .ToListAsync();

            return Results.Ok(pending);
        });

        app.MapPost("/api/machines/pending-actions/{id:int}/result", async (int id, HttpRequest request, ApplicationDbContext db, RemediationResultDto result) =>
        {
            var machine = await MachineAuth.AuthenticateAsync(request, db);
            if (machine is null)
                return Results.Unauthorized();

            var action = await db.RemediationActions.FirstOrDefaultAsync(r => r.Id == id);
            if (action is null || action.MachineId != machine.Id)
                return Results.NotFound();

            action.Status = result.Success ? RemediationStatus.Completed : RemediationStatus.Failed;
            action.CompletedAt = DateTimeOffset.UtcNow;
            action.ResultMessage = result.Message;

            await db.SaveChangesAsync();
            return Results.Ok();
        });
    }
}
