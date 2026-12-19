using CloudAndBear.Ui.Services;

/// <summary>Obaveštenja programa za provere: <see cref="Send"/> glumi program koji javlja poruku.</summary>
internal sealed class FakeAppNotifications : IAppNotifications
{
    public event Action<AppNotification>? Received;

    public int Starts { get; private set; }

    public void Start() => Starts++;

    public void Send(string app, string summary, string body) => Received?.Invoke(new AppNotification(app, summary, body));
}
