using System.ComponentModel.DataAnnotations;
namespace SkinAuto.Client.Shell.Features.Steam.AddSteamAuthenticator;

public sealed record ActivationRequirementResponse([property: AllowedValues("email", "sms")] string Channel, string PhoneHint);