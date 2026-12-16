using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SAIN.Preset.Shared.Models;
using SAINServerMod.Models.Requests;
using SAINServerMod.Web.Components;
using SAINServerMod.Web.Pages;
using Reports = SAINServerMod.Services.TacticalStartupReports;

int checks = 0;
void Require(bool ok, string detail)
{
    checks++;
    if (!ok) throw new Exception(detail);
}
var now = DateTime.UtcNow;
TacticalStartupReport Launch(string provider = "native", Guid? id = null) => new()
{
    Schema = 1, Launch = id ?? Guid.NewGuid(), Module = Guid.NewGuid(), Version = "4.5.1",
    Provider = provider, Step = provider == "startup-incomplete" ? "presets" : "complete"
};
async Task<string> Render(Reports reports)
{
    await using var services = new ServiceCollection().AddLogging().AddSingleton(reports).BuildServiceProvider();
    await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
    return await renderer.Dispatcher.InvokeAsync(async () =>
        (await renderer.RenderComponentAsync<TacticalStartupPanel>(ParameterView.Empty)).ToHtmlString());
}

var reports = new Reports();
var off = new Reports();
Require(off.Receive("session-one",Launch("off"),now) && (await Render(off)).Contains("SAIN ready (combat tactics off)"), "disabled tactics at startup");
string empty = await Render(reports);
Require(empty.Contains("No client startup report received") && !empty.Contains("SAIN ready"),"empty state");
Require(typeof(SainServerSettingsPage).GetCustomAttributes<AuthorizeAttribute>().Any(x => x.Policy == "Administrator"),"admin only");
var message = Launch();
var post = JsonSerializer.Deserialize<TacticalStartupRequest>(JsonSerializer.Serialize(message))!;
Require(reports.Receive("session-one", post, now),"posted report DTO");
Require(reports.Receive("session-one", post, now.AddMinutes(1)),"repeat acknowledged");
Require(reports.Read(now).Length == 1 && reports.Read(now)[0].ReceivedUtc == now,"duplicate cannot refresh retention");
var other = Launch("startup-incomplete", message.Launch);
other.Error = "<failed>";
Require(reports.Receive("session-two", other, now.AddSeconds(1)),"same launch id, separate SPT session");
other.Error = "changed";
var sameSession = Launch("standalone");
Require(reports.Receive("session-one", sameSession, now.AddSeconds(2)),"separate launches on same profile");
Require(reports.Receive("session-one", Launch("integration-failed"), now.AddSeconds(3)),"failed optional integration");
var html = await Render(reports);
foreach (string expected in new[]{"SAIN ready","SAIN startup failed","COMET standalone owns tactics","Tactical integration unavailable",
                                  "presets","&lt;failed&gt;",message.Launch.ToString("N")[..8],message.Module.ToString()})
    Require(html.Contains(expected), expected);
Require(!html.Contains("session-one") && !html.Contains("session-two") && !html.Contains("No client startup report received"),"private session, distinct reports");
var values = reports.Read(now.AddSeconds(4));
Require(values.Length == 4 && values.Count(x => x.Launch == message.Launch) == 2 && values[0].Provider == "integration-failed","separate latest rows");
Require(!reports.Receive("", message, now) && !reports.Receive(new string('0',24), message, now),"missing SPT session");
foreach (var mutate in new Action<TacticalStartupReport>[] { r=>r.Schema=0,r=>r.Provider="invalid",r=>r.Module=Guid.Empty,
        r=>r.Launch=Guid.Empty,r=>r.Version="",r=>r.Step="presets",r=>r.Step="fake",r=>r.Error=new string('x',121) })
{
    var invalid = Launch(); mutate(invalid);
    Require(!reports.Receive("session-one",invalid,now),"invalid report");
}
Require(reports.Read(now.AddDays(1)).Length == 3 && reports.Read(now.AddDays(1).AddSeconds(4)).Length == 0,"expire each launch independently");
var bounded = new Reports();
for (int i=0; i<36; i++) bounded.Receive("session-one",Launch(),now.AddMinutes(i));
Require(bounded.Read(now.AddHours(1)).Length == 32 && bounded.Read(now.AddHours(1))[^1].ReceivedUtc == now.AddMinutes(4),"bounded by receive time");
var concurrent = new Reports();
Parallel.For(0,20,i => concurrent.Receive("session-"+i,message,now));
Require(concurrent.Read(now).Length == 20,"concurrent independent clients");
var recovery = new Reports();
var failure = Launch("integration-failed");
var healthy = Launch();
foreach (var record in new[] {failure, failure, healthy, healthy, failure})
    Require(recovery.Receive("same-profile",record,now += TimeSpan.FromSeconds(1)), "restart report acknowledged");
Require(recovery.Read(now).Select(r=>r.Launch).SequenceEqual(new[]{healthy.Launch,failure.Launch}) &&
    recovery.Read(now)[0].Provider=="native", "late or duplicate errors cannot replace a restored launch");
Console.WriteLine($"{checks} startup report checks passed, including the rendered admin component.");
