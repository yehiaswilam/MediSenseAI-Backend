using MediSenseAPIa.Data;
using MediSenseAPIa.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Controllers
{
    // أي حد عامل دخول بيشوف التنبيهات بتاعته هو بس
    [Route("api/notifications")]
    [Authorize]
    public class NotificationsController : AppControllerBase
    {
        private readonly AppDbContext _db;

        public NotificationsController(AppDbContext db)
        {
            _db = db;
        }

        // GET: api/notifications?unreadOnly=true (آخر 100 تنبيه)
        [HttpGet]
        public async Task<ActionResult<NotificationListDto>> GetMine([FromQuery] bool unreadOnly = false, CancellationToken cancellationToken = default)
        {
            var mine = _db.Notifications.Where(n => n.UserId == CurrentUserId);

            var items = await (unreadOnly ? mine.Where(n => !n.IsRead) : mine)
                .OrderByDescending(n => n.CreatedAt)
                .ThenByDescending(n => n.Id)
                .Take(100)
                .ToListAsync(cancellationToken);

            var unreadCount = await mine.CountAsync(n => !n.IsRead, cancellationToken);
            return new NotificationListDto(unreadCount, items.Select(n => n.ToDto()).ToList());
        }

        // POST: api/notifications/5/read (تعليم تنبيه إنه اتقرا)
        [HttpPost("{id:int}/read")]
        public async Task<IActionResult> MarkRead(int id, CancellationToken cancellationToken)
        {
            var notification = await _db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == CurrentUserId, cancellationToken);
            if (notification == null)
            {
                return NotFound();
            }

            notification.IsRead = true;
            await _db.SaveChangesAsync(cancellationToken);
            return NoContent();
        }

        // POST: api/notifications/read-all (تعليم كل التنبيهات إنها اتقرت)
        [HttpPost("read-all")]
        public async Task<ActionResult<UpdatedCountResponse>> MarkAllRead(CancellationToken cancellationToken)
        {
            var updated = await _db.Notifications
                .Where(n => n.UserId == CurrentUserId && !n.IsRead)
                .ExecuteUpdateAsync(setters => setters.SetProperty(n => n.IsRead, true), cancellationToken);

            return new UpdatedCountResponse(updated);
        }
    }
}
