namespace Commerce.Application.Services.Order.NotificationNotices;

using System;
using System.Linq;
using System.Text.Json;
using Commerce.Application.Interfaces;
using Commerce.Domain.Entities;
using Commerce.Domain.Enums;

/// <summary>
/// Enqueues "order-buyer-cancellations" notifications when a buyer cancels a sub-order before seller confirmation.
/// </summary>
public static class OrderBuyerCancellationNotices
{
    public const string Kind = "order-buyer-cancellations";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public static void Enqueue(ICommerceDbContext db, INotificationSettings? settings, SubOrder subOrder, string? reason)
    {
        if (settings is not { Enabled: true })
            return;

        var eventId = NotificationEventIdGenerator.Generate(Kind, subOrder.Id, "buyer-cancel");
        if (db.NotificationOutbox.Local.Any(x => x.EventId == eventId))
            return;

        var now = DateTimeOffset.UtcNow;
        var effectiveReason = string.IsNullOrWhiteSpace(reason) ? "Buyer cancelled sub-order." : (reason.Length > 500 ? reason[..500] : reason);
        var shopId = subOrder.ShopId;
        var isAwaitingData = !shopId.HasValue || shopId.Value == Guid.Empty;

        var payload = new
        {
            sourceEventId = eventId,
            orderId = subOrder.Id,
            shopId = shopId ?? Guid.Empty,
            buyerUserId = subOrder.BuyerId,
            sellerUserId = subOrder.SellerId,
            orderKind = "Regular",
            orderNo = subOrder.SubOrderNo,
            orderStatus = "Cancelled",
            reason = effectiveReason,
            paidAt = subOrder.PaidAt ?? now,
            cancelledAt = subOrder.CancelledAt ?? now
        };

        var payloadJson = JsonSerializer.Serialize(payload, Json);

        db.NotificationOutbox.Add(new NotificationOutboxItem
        {
            Id = Guid.NewGuid(),
            EventId = eventId,
            Kind = Kind,
            SubOrderId = subOrder.Id,
            SellerUserId = subOrder.SellerId,
            PayloadJson = payloadJson,
            Status = isAwaitingData ? NotificationOutboxStatus.AwaitingData : NotificationOutboxStatus.Pending,
            NextRetryAt = now,
            GiveUpAt = now.AddHours(24),
            CreatedAt = now,
            UpdatedAt = now
        });
    }
}
