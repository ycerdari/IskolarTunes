namespace IskolarTunes.ViewModels;

public sealed record NotificationItemViewModel(
    int Id, NotificationType Type, string ActorName, string Text, bool IsRead, DateTime CreatedAt, bool CanFollowBack);

public sealed record NotificationPanelViewModel(
    string Tab, int Page, bool HasNextPage, int UnreadCount, IReadOnlyList<NotificationItemViewModel> Items);
