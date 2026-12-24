using SkinAuto.Client.Shell.ExceptionHandlers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SkinAuto.Client.Integration.Tests.Harness;

// What a refusal says and what it left behind, so a test of one asserts both rather than the status code alone.
public static class ResponseReads
{
    public static async Task<string> ProblemDetailAsync(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemResponse>())!.Detail;

    public static async Task<string?> MessageAsync(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<string>();

    public static async Task<int> CountAsync(this HttpClient client, string url) =>
        (await client.GetFromJsonAsync<JsonElement>(url)).GetArrayLength();

    public static async Task<JsonElement> JsonAsync(this HttpClient client, string url) =>
        await client.GetFromJsonAsync<JsonElement>(url);
}