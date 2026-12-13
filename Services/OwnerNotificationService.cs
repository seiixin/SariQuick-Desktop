using System;
using System.Collections.Generic;
using System.Linq;
using SihyuPOSPayroll.Models;

namespace SihyuPOSPayroll.Services
{
    /// <summary>Builds concise, owner-facing alerts from the current POS data.</summary>
    public sealed class OwnerNotificationService
    {
        private readonly InventoryService _inventoryService = new();
        private const string NotificationSettingsPage = "notifications";

        /// <summary>
        /// Loads notification keys already marked as read by this user.
        /// Read states are stored in app_settings, so they survive logout and future sessions.
        /// </summary>
        public HashSet<string> GetReadNotificationKeys(int userId)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            if (userId <= 0) return keys;

            foreach (var notification in GetNotifications())
            {
                if (AppSettingsService.GetIntSetting(
                        NotificationSettingsPage,
                        NotificationKey(notification),
                        defaultValue: 0,
                        user: userId.ToString()) == 1)
                {
                    keys.Add(NotificationKey(notification));
                }
            }

            return keys;
        }

        /// <summary>Persists a notification's read state for the signed-in user.</summary>
        public void MarkAsRead(OwnerNotification notification, int userId)
        {
            if (userId <= 0) return;

            AppSettingsService.SetIntSetting(
                NotificationSettingsPage,
                NotificationKey(notification),
                value: 1,
                user: userId.ToString());
        }

        /// <summary>Uses a stable title-based identity so changing alert counts does not reset read state.</summary>
        public static string NotificationKey(OwnerNotification notification) => notification.Title;

        public List<OwnerNotification> GetNotifications()
        {
            var notifications = new List<OwnerNotification>();
            var inventory = _inventoryService.GetAllItems().ToList();
            var today = DateTime.Today;

            var expired = inventory.Count(i => i.ExpiryDate.HasValue && i.ExpiryDate.Value.Date < today);
            if (expired > 0)
            {
                notifications.Add(new OwnerNotification
                {
                    Title = "Expired inventory",
                    Message = $"{expired} SKU{(expired == 1 ? "" : "s")} already expired. Remove or quarantine before selling.",
                    Icon = "\uE7BA",
                    Severity = OwnerNotificationSeverity.Critical
                });
            }

            var expiring = inventory.Count(i => i.ExpiryDate.HasValue &&
                                                 i.ExpiryDate.Value.Date >= today &&
                                                 i.ExpiryDate.Value.Date <= today.AddDays(7));
            if (expiring > 0)
            {
                notifications.Add(new OwnerNotification
                {
                    Title = "Expiry action needed",
                    Message = $"{expiring} SKU{(expiring == 1 ? "" : "s")} will expire within 7 days.",
                    Icon = "\uE787",
                    Severity = OwnerNotificationSeverity.Warning
                });
            }

            var lowStock = inventory.Count(i => i.Quantity <= 10);
            if (lowStock > 0)
            {
                notifications.Add(new OwnerNotification
                {
                    Title = "Low stock warning",
                    Message = $"{lowStock} SKU{(lowStock == 1 ? "" : "s")} { (lowStock == 1 ? "is" : "are") } at or below 10 units.",
                    Icon = "\uE7BA",
                    Severity = OwnerNotificationSeverity.Warning
                });
            }

            var todaySales = SalesService.GetTodayTotal();
            var yesterdaySales = SalesService.GetYesterdayTotal();
            if (yesterdaySales > 0 && todaySales < yesterdaySales * 0.70m)
            {
                notifications.Add(new OwnerNotification
                {
                    Title = "Sales pace is down",
                    Message = $"Today's sales are {todaySales / yesterdaySales:P0} of yesterday's total so far.",
                    Icon = "\uE8A5",
                    Severity = OwnerNotificationSeverity.Warning
                });
            }
            else if (DateTime.Now.Hour >= 15 && todaySales == 0 && yesterdaySales > 0)
            {
                notifications.Add(new OwnerNotification
                {
                    Title = "No sales recorded today",
                    Message = "There are still no paid sales recorded as of this afternoon.",
                    Icon = "\uE8A5",
                    Severity = OwnerNotificationSeverity.Info
                });
            }

            if (notifications.Count == 0)
            {
                notifications.Add(new OwnerNotification
                {
                    Title = "All clear",
                    Message = "No urgent inventory or sales warnings right now.",
                    Icon = "\uE73E",
                    Severity = OwnerNotificationSeverity.Info
                });
            }

            return notifications;
        }
    }
}
