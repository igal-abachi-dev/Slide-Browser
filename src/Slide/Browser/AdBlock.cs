namespace Slide.Browser.Browser;

/// <summary>
/// What is not fetched: well-known advertising and tracking servers, on every site the user has not excused.
/// The list is short on purpose, because the engine checks every request against every line of it.
/// Payments, captchas, sign-in buttons and ad click redirects are left alone: blocking them breaks things.
/// </summary>
public sealed record AdBlock(bool On, IReadOnlyList<string> Excused)
{
    public static readonly AdBlock Off = new(false, []);

    /// <summary>Each stands for the name itself and every name under it.</summary>
    private const string Hosts = """
        doubleclick.net googlesyndication.com googletagservices.com googletagmanager.com google-analytics.com
        analytics.google.com adservice.google.com 2mdn.net adnxs.com adsrvr.org adform.net adroll.com
        rubiconproject.com pubmatic.com openx.net casalemedia.com criteo.com criteo.net taboola.com outbrain.com
        amazon-adsystem.com smartadserver.com 3lift.com sharethrough.com bidswitch.net mathtag.com rlcdn.com
        sitescout.com yieldmo.com teads.tv lijit.com sovrn.com gumgum.com media.net mgid.com revcontent.com
        yieldlab.net yieldlove.com indexww.com stickyadstv.com spotxchange.com spotx.tv tremorhub.com
        contextweb.com emxdgt.com 33across.com sonobi.com triplelift.com undertone.com zemanta.com
        adsafeprotected.com moatads.com doubleverify.com iasds01.com flashtalking.com serving-sys.com
        eyeota.net everesttech.net demdex.net omtrdc.net 2o7.net bluekai.com krxd.net exelator.com agkn.com
        crwdcntrl.net tapad.com adsymptotic.com bidr.io id5-sync.com liadm.com quantserve.com quantcount.com
        scorecardresearch.com chartbeat.com chartbeat.net hotjar.com mouseflow.com fullstory.com
        crazyegg.com clarity.ms mixpanel.com amplitude.com segment.io segment.com heapanalytics.com
        newrelic.com nr-data.net parsely.com permutive.com permutive.app cxense.com optimizely.com
        ads-twitter.com analytics.twitter.com ads.linkedin.com snap.licdn.com analytics.tiktok.com
        ads.yahoo.com analytics.yahoo.com bat.bing.com mc.yandex.ru an.yandex.ru
        popads.net popcash.net propellerads.com adsterra.com exoclick.com onclickads.net juicyads.com
        trafficjunky.net hilltopads.net adcash.com
        hightouch-events.com the-ozone-project.com presage.io ad-delivery.net bouncex.net bounceexchange.com
        cootlogix.com adtrafficquality.google dxmdp.com ophan.theguardian.com bids.ws outbrainimg.com wknd.ai
        kueezrtb.com a-mo.net a-mx.com blueconic.net tagdeliver.com eu-1-id5-sync.com id5-tech.io seedtag.com
        ml314.com browsiprod.com impactify.media dns-finder.com wmcdp.io brightline.tv dv.tech btloader.com
        openxcdn.net creativecdn.com rtbhouse.com blismedia.com kargo.com cloudflareinsights.com
        """;

    /// <summary>Trackers that live at one path of a server otherwise wanted.</summary>
    private static readonly string[] Paths = [@"*://www.facebook.com/tr\?*", "*://www.facebook.com/tr/*"];

    /// <summary>The engine's own wildcard form: <c>*</c> is any run of characters.</summary>
    public static IReadOnlyList<string> Patterns { get; } =
    [
        .. Hosts.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(host => new[] { $"*://{host}/*", $"*://*.{host}/*" }),
        .. Paths,
    ];

    public bool Applies(string url) => On && !(HostOf(url) is { } host && Excused.Contains(host));

    public static string? HostOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var parsed) && parsed.Host.Length > 0 ? parsed.Host : null;
}
