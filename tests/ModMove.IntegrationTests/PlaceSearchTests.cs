using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModMove.Application;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Features.Catalog.Queries.SearchPlaces;
using ModMove.Domain.Exceptions;
using ModMove.Infrastructure;
using ModMove.Infrastructure.ExternalServices.MapVina;
using ModMove.WebApi.Controllers.Public;
using Microsoft.AspNetCore.RateLimiting;
using System.Reflection;
using ValidationException = ModMove.Application.Common.Exceptions.ValidationException;

namespace ModMove.IntegrationTests;

/// <summary>Address suggestions for the booking form (DECISIONS 3.4): MapVina on the server, cached, and never starving the fare estimate.</summary>
public class PlaceSearchTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Answers with the queued body/status and the allowance headers MapVina sends; counts calls.</summary>
    private sealed class Upstream : HttpMessageHandler
    {
        public int Requests { get; private set; }
        public string? LastUrl { get; private set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Body { get; set; } = Ok("""{"name":"Đại Học FPT","formatted_address":"Xã Thạch Hòa, Huyện Thạch Thất, Thành phố Hà Nội","geometry":{"location":{"lat":21.01323,"lng":105.52713}}}""");
        public int RemainingToday { get; set; } = 4989;
        public int SecondsToReset { get; set; } = 28000;

        public static string Ok(params string[] results) => $$"""{"status":"OK","results":[{{string.Join(',', results)}}]}""";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            LastUrl = request.RequestUri!.AbsoluteUri;
            var response = new HttpResponseMessage(Status) { Content = new StringContent(Body, Encoding.UTF8, "application/json") };
            response.Headers.Add("X-RateLimit-Remaining-Day", RemainingToday.ToString());
            response.Headers.Add("RateLimit-Reset", SecondsToReset.ToString());
            return Task.FromResult(response);
        }
    }

    private static (MapVinaPlaceSearch Search, Upstream Http, Clock Time) Build()
    {
        var http = new Upstream();
        var time = new Clock();
        var search = new MapVinaPlaceSearch(new HttpClient(http), new MapVinaOptions { ApiKey = "secret-maps-key" },
            new MemoryCache(new MemoryCacheOptions()), new PlaceSearchBudget(time));
        return (search, http, time);
    }

    [Fact]
    public async Task Gives_the_label_and_the_point_of_each_place()
    {
        var (search, _, _) = Build();

        var found = await search.SearchAsync("Đại học FPT", CancellationToken.None);

        var place = Assert.Single(found);
        Assert.Equal("Đại Học FPT, Xã Thạch Hòa, Huyện Thạch Thất, Thành phố Hà Nội", place.Address);
        Assert.Equal(21.01323m, place.Latitude);
        Assert.Equal(105.52713m, place.Longitude);
    }

    [Fact]
    public async Task Sends_the_text_encoded_with_the_key_and_in_Vietnamese()
    {
        var (search, http, _) = Build();

        await search.SearchAsync("Lê Lợi & Quận 1", CancellationToken.None);

        Assert.Contains("query=L%C3%AA%20L%E1%BB%A3i%20%26%20Qu%E1%BA%ADn%201", http.LastUrl);
        Assert.Contains("language=vi", http.LastUrl);
        Assert.Contains("key=secret-maps-key", http.LastUrl);
    }

    [Theory]
    [InlineData("123 Đường Lê Lợi", "123 Đường Lê Lợi, Phường Bến Thành", "123 Đường Lê Lợi, Phường Bến Thành")] // address already starts with the name
    [InlineData("Lion Travel", "123 Đường Lê Lợi, Phường Bến Thành", "Lion Travel, 123 Đường Lê Lợi, Phường Bến Thành")]
    [InlineData("", "Phường Bến Thành", "Phường Bến Thành")]
    [InlineData("Chợ Bến Thành", "", "Chợ Bến Thành")]
    public void Label_does_not_repeat_the_name(string name, string address, string expected) =>
        Assert.Equal(expected, MapVinaPlaceSearch.LabelOf(name, address));

    [Fact]
    public async Task Skips_duplicates_and_places_without_a_point_and_gives_at_most_six()
    {
        var (search, http, _) = Build();
        static string Place(int i) => "{\"name\":\"Nơi " + i + "\",\"formatted_address\":\"Hà Nội\",\"geometry\":{\"location\":{\"lat\":21,\"lng\":105}}}";
        http.Body = Upstream.Ok(Place(1), Place(1), """{"name":"Không có điểm","formatted_address":"Hà Nội"}""",
            Place(2), Place(3), Place(4), Place(5), Place(6), Place(7));

        var found = await search.SearchAsync("nơi", CancellationToken.None);

        Assert.Equal(6, found.Count);
        Assert.Equal(["Nơi 1, Hà Nội", "Nơi 2, Hà Nội", "Nơi 3, Hà Nội", "Nơi 4, Hà Nội", "Nơi 5, Hà Nội", "Nơi 6, Hà Nội"], found.Select(p => p.Address));
    }

    [Fact]
    public async Task Same_text_is_asked_of_MapVina_once_whatever_the_case_or_spaces()
    {
        var (search, http, _) = Build();

        await search.SearchAsync("Đại học FPT", CancellationToken.None);
        await search.SearchAsync("  đại   HỌC fpt ", CancellationToken.None);

        Assert.Equal(1, http.Requests);
    }

    [Fact]
    public async Task No_result_is_an_empty_list_and_is_remembered()
    {
        var (search, http, _) = Build();
        http.Body = """{"status":"ZERO_RESULTS","results":[]}""";

        Assert.Empty(await search.SearchAsync("xyzxyz123", CancellationToken.None));
        Assert.Empty(await search.SearchAsync("xyzxyz123", CancellationToken.None));

        Assert.Equal(1, http.Requests);
    }

    [Fact]
    public async Task A_failure_is_thrown_and_not_remembered()
    {
        var (search, http, _) = Build();
        http.Status = HttpStatusCode.InternalServerError;
        await Assert.ThrowsAsync<HttpRequestException>(() => search.SearchAsync("Mỹ Đình", CancellationToken.None));

        http.Status = HttpStatusCode.OK;
        Assert.NotEmpty(await search.SearchAsync("Mỹ Đình", CancellationToken.None));
        Assert.Equal(2, http.Requests);
    }

    [Fact]
    public async Task A_denied_key_in_the_body_is_thrown()
    {
        var (search, http, _) = Build();
        http.Body = """{"status":"REQUEST_DENIED"}""";

        await Assert.ThrowsAsync<InvalidOperationException>(() => search.SearchAsync("Mỹ Đình", CancellationToken.None));
    }

    [Fact]
    public async Task Stops_when_the_daily_allowance_is_nearly_used_up_so_fare_estimates_keep_working()
    {
        var (search, http, _) = Build();
        http.RemainingToday = PlaceSearchBudget.Reserve - 1;
        await search.SearchAsync("Mỹ Đình", CancellationToken.None); // this answer tells us the allowance is low

        var error = await Assert.ThrowsAsync<DomainException>(() => search.SearchAsync("Bến Thành", CancellationToken.None));

        Assert.Equal("PLACE_SEARCH_UNAVAILABLE", error.Code);
        Assert.Equal(1, http.Requests); // the second text never reached MapVina
    }

    [Fact]
    public async Task Cached_texts_are_still_answered_when_the_allowance_is_low()
    {
        var (search, http, _) = Build();
        http.RemainingToday = 10;
        await search.SearchAsync("Mỹ Đình", CancellationToken.None);

        Assert.NotEmpty(await search.SearchAsync("mỹ đình", CancellationToken.None));
    }

    [Fact]
    public async Task Works_again_after_the_daily_allowance_resets()
    {
        var (search, http, time) = Build();
        http.RemainingToday = 5;
        http.SecondsToReset = 3600;
        await search.SearchAsync("Mỹ Đình", CancellationToken.None);
        await Assert.ThrowsAsync<DomainException>(() => search.SearchAsync("Bến Thành", CancellationToken.None));

        time.Now = time.Now.AddHours(1).AddSeconds(1);
        http.RemainingToday = 4999;

        Assert.NotEmpty(await search.SearchAsync("Bến Thành", CancellationToken.None));
    }

    [Fact]
    public async Task Query_goes_through_the_pipeline_and_returns_label_and_point()
    {
        var app = new TestApp();

        var found = await app.Sender.Send(new SearchPlacesQuery("  Đại học FPT "));

        Assert.Equal(new PlaceSuggestionResponse("Đại Học FPT, Thạch Hòa, Hà Nội", 21.0132m, 105.5271m), Assert.Single(found));
        Assert.Equal(["Đại học FPT"], app.Places.Queries); // trimmed before it goes to the provider
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ab")]
    [InlineData(" a ")]
    public async Task Text_shorter_than_three_characters_is_refused_before_MapVina_is_asked(string text)
    {
        var app = new TestApp();

        await Assert.ThrowsAsync<ValidationException>(() => app.Sender.Send(new SearchPlacesQuery(text)));

        Assert.Empty(app.Places.Queries);
    }

    [Fact]
    public async Task Text_longer_than_200_characters_is_refused()
    {
        var app = new TestApp();

        await Assert.ThrowsAsync<ValidationException>(() => app.Sender.Send(new SearchPlacesQuery(new string('a', 201))));
        Assert.NotEmpty(await app.Sender.Send(new SearchPlacesQuery(new string('a', 200))));
    }

    private static IConfiguration Config(params (string Key, string Value)[] extra) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Server=localhost;Database=none;User=x;Password=y",
            ["Jwt:SigningKey"] = new string('k', 48),
        }.Concat(extra.Select(e => new KeyValuePair<string, string?>(e.Key, e.Value)))).Build();

    [Fact]
    public void With_a_key_the_app_uses_MapVina_suggestions_and_without_one_still_starts()
    {
        var withKey = new ServiceCollection().AddLogging().AddInfrastructure(Config(("MapVina:ApiKey", "k")));
        using (var provider = withKey.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }))
            Assert.IsType<MapVinaPlaceSearch>(provider.GetRequiredService<IPlaceSearch>());

        var withoutKey = new ServiceCollection().AddLogging().AddInfrastructure(Config());
        using (var provider = withoutKey.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }))
            Assert.IsType<NotConfiguredPlaceSearch>(provider.GetRequiredService<IPlaceSearch>());
    }

    [Fact]
    public async Task Without_a_key_suggestions_report_unavailable_so_the_apps_use_their_fallback() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => new NotConfiguredPlaceSearch().SearchAsync("Hà Nội", CancellationToken.None));

    [Fact]
    public void Suggestions_are_rate_limited_per_IP_but_looser_than_login()
    {
        Assert.Equal(AuthRateLimit.PlacesPolicy, typeof(PlacesController).GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
        Assert.True(AuthRateLimit.PlacesPermitsPerMinute > AuthRateLimit.PermitsPerMinute);
    }
}
