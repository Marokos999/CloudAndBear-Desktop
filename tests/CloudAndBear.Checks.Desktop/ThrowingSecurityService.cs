using CloudAndBear.Ui.Services;

/// <summary>Provera zaštite koja puca: kartica Bezbednost mora da javi grešku, a ne da sruši Podešavanja.</summary>
public sealed class ThrowingSecurityService : ISecurityService
{
    public Task<IReadOnlyList<SecurityCheck>> CheckAsync() => throw new InvalidOperationException("systemctl nije dostupan");
}
