using System.Text;
using System.Text.Json;
using Slide.Browser.Engine;
using Xunit;

namespace Slide.Browser.Tests.Fuzz;

/// <summary>
/// Page titles, addresses and messages reach us inside the engine's messages, so those are attacker
/// shaped. Reading one may fail, in the ways the connection expects and survives.
/// </summary>
public class EngineMessageFuzzTests
{
    private static readonly string[] Messages =
    [
        """{"method":"Page.screencastFrame","params":{"data":"aGVsbG8gd29ybGQ=","metadata":{"offsetTop":0},"sessionId":3},"sessionId":"A"}""",
        """{"id":7,"result":{"frameId":"F","loaderId":"L"},"sessionId":"A"}""",
        """{"id":8,"error":{"code":-32000,"message":"No such node"}}""",
        """{"method":"Target.targetInfoChanged","params":{"targetInfo":{"targetId":"T","title":"\ud800 שלום","url":"http://a/"}}}""",
    ];

    /// <summary>Characters that upset a JSON reader.</summary>
    private static ReadOnlySpan<byte> Damage => "{}[]\",:\\0129-.eudtfn \u0001"u8;

    [Fact]
    public void A_damaged_message_is_reported_never_fatal()
    {
        var random = new Random(8);
        for (var i = 0; i < 200_000; i++)
        {
            var bytes = Encoding.UTF8.GetBytes(Messages[i % Messages.Length]);
            for (var n = random.Next(1, 6); n > 0; n--)
                bytes[random.Next(bytes.Length)] = Damage[random.Next(Damage.Length)];
            var span = i % 4 == 0 ? bytes.AsSpan(0, random.Next(bytes.Length)) : bytes.AsSpan();
            try
            {
                var message = CdpMessage.Read(span);
                if (message.Method == "Page.screencastFrame") message.Frame()?.Dispose();
                else
                {
                    var element = CdpMessage.Element(message.Params);
                    _ = CdpMessage.Element(message.Result);
                    if (element.ValueKind == JsonValueKind.Object) _ = element.ToString();
                }
            }
            catch (Exception e) when (CdpConnection.IsUnreadable(e)) { }
            catch (Exception e)
            {
                Assert.Fail($"{e.GetType().Name} for {Nasty.Shown(Encoding.UTF8.GetString(span))}: {e.Message}");
            }
        }
    }
}
