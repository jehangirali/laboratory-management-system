using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using LaboratoryManagement.Application.Common;
using LaboratoryManagement.Application.Interfaces;
using LaboratoryManagement.Application.Services;
using LaboratoryManagement.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LaboratoryManagement.Desktop.Services;

public sealed record ClientActivationRequest(string Name, string Email, string Address, string Phone);

public sealed class ClientActivationService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly IAppDbContextFactory _factory;
    private readonly SettingsService _settings;
    private readonly string _activationUrl;

    public ClientActivationService(
        IAppDbContextFactory factory,
        SettingsService settings,
        IConfiguration configuration)
    {
        _factory = factory;
        _settings = settings;
        _activationUrl = configuration["ActivationUrl"]
            ?? throw new InvalidOperationException("Activation URL 'ActivationUrl' is missing.");
        if (!Uri.TryCreate(_activationUrl, UriKind.Absolute, out _))
            throw new InvalidOperationException("Activation URL 'ActivationUrl' is invalid.");
        using var db = _factory.Create();
        IsActivated = db.AppSettings.Any(s =>
            s.Key == SettingKeys.LabIsActive && s.Value == "true");
    }

    public bool IsActivated { get; private set; }
    public event Action<bool>? ActivationChanged;

    public async Task ActivateAsync(ClientActivationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Address) ||
            string.IsNullOrWhiteSpace(request.Phone))
            throw new BusinessRuleException("Name, email, address and phone are required for activation.");

        using var response = await Http.PostAsJsonAsync(_activationUrl, new
        {
            name = request.Name.Trim(),
            email = request.Email.Trim(),
            city = request.Address.Trim(),
            phone = request.Phone.Trim()
        });

        if (response.StatusCode != HttpStatusCode.OK && response.StatusCode != HttpStatusCode.Conflict)
            throw new HttpRequestException(
                $"Activation failed: the server returned HTTP {(int)response.StatusCode} ({response.StatusCode}).",
                null,
                response.StatusCode);

        await using var db = _factory.Create();
        var activation = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == SettingKeys.LabIsActive);
        if (activation == null)
        {
            db.AppSettings.Add(new AppSetting
            {
                Key = SettingKeys.LabIsActive,
                Value = "true",
                Group = "Laboratory",
                Description = "Whether this laboratory installation has been activated"
            });
        }
        else
        {
            activation.Value = "true";
        }
        await db.SaveChangesAsync();
        await _settings.RefreshAsync(refreshWorkflow: false);

        IsActivated = true;
        ActivationChanged?.Invoke(true);
    }
}
