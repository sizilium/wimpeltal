using System;

namespace Wimpeltal
{
    /// <summary>
    /// Every notification at the moment it is added (<see cref="Player.AddNotification"/>),
    /// also those the player filters out or never opens. Hosts may listen, e.g. the
    /// web chronicle of the current game. Listeners must not change the game; the
    /// feed itself keeps and saves nothing.
    /// </summary>
    internal static class NotificationFeed
    {
        internal static event Action<Player, Notification> Added;

        internal static void Raise(Player player, Notification notification) =>
            Added?.Invoke(player, notification);
    }
}
