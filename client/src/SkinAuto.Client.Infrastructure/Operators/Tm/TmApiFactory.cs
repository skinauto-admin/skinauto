using Refit;
using SkinAuto.Client.Domain;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal sealed class TmApiFactory(IHttpClientFactory httpClientFactory)
{
    private static readonly RefitSettings Settings =
        new(new SystemTextJsonContentSerializer(new JsonSerializerOptions(JsonSerializerDefaults.Web)));

    public static string ClientName(Game game) => $"market-{game}";

    public ITmApi For(Game game) => RestService.For<ITmApi>(httpClientFactory.CreateClient(ClientName(game)), Settings);
}