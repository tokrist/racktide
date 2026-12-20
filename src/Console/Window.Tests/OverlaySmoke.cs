using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;

// Windows-only integration test. Serve the real Console UI with synthetic
// data and use a disposable WinForms window in place of the Unity process.
static class OverlaySmoke
{
    const string Origin = "http://127.0.0.1:8178/";
    public static void Run(string helper, string web)
    {
        using var listener = new HttpListener();
        listener.Prefixes.Add(Origin);
        listener.Start();
        Exception? error = null;
        var thread = new Thread(() =>
        {
            ApplicationConfiguration.Initialize();
            using var standIn = new Form { Text = "RackTide display test", ClientSize = new(1152, 720) };
            standIn.Shown += async (_, _) =>
            {
                try { await Verify(Path.GetFullPath(helper), Path.GetFullPath(web), listener, standIn); }
                catch (Exception ex) { error = ex; }
                finally { standIn.Close(); }
            };
            Application.Run(standIn);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw new Exception("Console host integration failed", error);
    }

    static async Task Verify(string helper, string web, HttpListener listener, Form standIn)
    {
        var cabling = Path.GetFullPath("../../../../../CableFlow/Planner/Web", AppContext.BaseDirectory);
        // The loopback server only serves the known UI assets from memory.
        // Request URLs never participate in a filesystem lookup.
        var assets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in new[] { "app.js", "columns.js", "layout.js", "style.css", "theme.js", "topology.js", "ui.js" })
            assets.Add("/" + file, File.ReadAllText(Path.Combine(web, file)));
        foreach (var file in new[] { "app.js", "map-view.js", "overhead-map.js", "review.js", "route-editor.js", "style.css", "workspace.js" })
            assets.Add("/cableflow/" + file, File.ReadAllText(Path.Combine(cabling, file)));
        var world = PairFixture();
        var data = Directory.CreateTempSubdirectory("racktide-display-");
        Console.WriteLine("Isolated profile " + data.FullName);
        var start = new ProcessStartInfo(helper)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardInput = true
        };
        foreach (var arg in new[] { Environment.ProcessId.ToString(), Origin, Path.Combine(data.FullName, "browser"), "--managed" })
            start.ArgumentList.Add(arg);
        for (var pass = 0; pass < 2; ++pass)
        {
            using var host = Process.Start(start)!;
            try
            {
                using var timeout = new CancellationTokenSource(25000);
                while (true)
                {
                    var request = await listener.GetContextAsync().WaitAsync(timeout.Token);
                    var path = request.Request.Url!.AbsolutePath;
                    var response = request.Response;
                    response.ContentType = path.EndsWith(".js") ? "text/javascript" : path.EndsWith(".css") ? "text/css" :
                        path.StartsWith("/api/") ? "application/json" : "text/html";
                    string body = path switch
                    {
                        "/" => File.ReadAllText(Path.Combine(web, "index.html")).Replace("</body>", "<script>const pass=" + pass + ";" + Test + "</script></body>"),
                        "/api/session" => """{"cablingAvailable":true}""",
                        "/api/snapshot" => """{"version":"1.2.2","ready":false,"racks":[],"devices":[]}""",
                        "/cableflow/" => File.ReadAllText(Path.Combine(cabling, "index.html")),
                        "/cableflow/api/session" => """{"token":"test"}""",
                        "/cableflow/api/state" => world,
                        "/cableflow/api/template-peers" when request.Request.QueryString["source"] == "R2" && request.Request.QueryString["target"] == "R4" =>
                            """{"sw1":"sw3","sw2":"sw4"}""",
                        _ => assets.GetValueOrDefault(path, "")
                    };
                    var bytes = Encoding.UTF8.GetBytes(body);
                    response.Close(bytes, false);
                    if (path == "/fail") throw new Exception(request.Request.Url.Query);
                    if (path == "/resize") standIn.Width -= 110;
                    if (path == "/resume") { await Task.Delay(350); await host.StandardInput.WriteLineAsync("cabling"); }
                    if (path == "/done") break;
                }
            }
            finally
            {
                host.StandardInput.Close();
                await host.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
            if (host.ExitCode != 0 || File.ReadAllText(Path.Combine(data.FullName, "display-mode.txt")) != (pass == 0 ? "Window" : "Overlay"))
                throw new Exception("Display selection was not saved or host did not shut down cleanly.");
        }
        Console.WriteLine("PASS overlay default, fit, resize, switch, restore, Cabling, peer suggestions and override, F7, Esc, state retention and session shutdown");
    }

    static string PairFixture()
    {
        var racks = Enumerable.Range(1, 4).Select(n => new { id = "R" + n, name = "R" + n, position = new { x = n * .7, y = 0, z = 0 } }).ToArray();
        var devices = new[] { "sw1", "sw2", "s2", "sw3", "sw4", "s4" }.Select((id, i) =>
        {
            var rack = racks[new[] { 0, 0, 1, 2, 2, 3 }[i]];
            return new { id, name = id, rackId = rack.id, kind = id.StartsWith("sw") ? "switch" : "server", model = "test", rack.position };
        }).ToArray();
        var ports = devices.SelectMany(d => Enumerable.Range(0, 2).Select(index => new { id = d.id + index, deviceId = d.id, index, medium = "UTP", family = -1, moduleId = -1, cableId = -1, d.position }));
        var wires = new[] { new { id = 1, a = "s20", b = "sw10", medium = "UTP", color = "#112233" }, new { id = 2, a = "s21", b = "sw20", medium = "UTP", color = "#334455" } };
        var empty = Array.Empty<string>();
        return JsonSerializer.Serialize(new
        {
            ready = true,
            revision = 1,
            busy = false,
            planId = "",
            rules = new { },
            presets = empty,
            orphanedRules = empty,
            world = new { racks, devices, ports, wires, edges = empty, holders = empty, lanes = empty, sections = empty, modules = empty }
        });
    }

    const string Test = """
    const fail=msg=>fetch('/fail?'+encodeURIComponent(msg));
    addEventListener('error',e=>fail(e.message));
    addEventListener('unhandledrejection',e=>fail(e.reason));
    const wait=async (check,name)=>{
      for(let i=0;i<100;i++){if(check())return;await new Promise(r=>setTimeout(r,40));}
      throw Error(name);
    };
    addEventListener('load',async()=>{
      const $=s=>document.querySelector(s), mode=m=>$('[data-display="'+m+'"]'),
        active=m=>mode(m).getAttribute('aria-pressed')==='true',
        key=(doc,k)=>doc.body.dispatchEvent(new KeyboardEvent('keydown',{key:k,bubbles:true,cancelable:true}));
      await wait(()=>active(pass?'window':'overlay'),'initial mode');
      if(!pass){
        if(!$('#console-display').offsetWidth||!$('#return-game').offsetWidth)throw Error('missing display controls');
        if(outerWidth>1152||outerHeight>720)throw Error('overlay larger than client');
        const w=innerWidth;
        await fetch('/resize');await wait(()=>innerWidth<w-60,'resize');
        location.hash='devices';
        mode('window').click();await wait(()=>active('window'),'detach');
        if(!$('#return-game').hidden||location.hash!=='#devices')throw Error('lost page');
        key(document,'F7');await fetch('/resume');
        await wait(()=>location.hash==='#cabling'&&$('iframe')?.contentWindow.CableFlowWorkspace?.selection().entities.length===4,'resume to Cabling');
        const frame=$('iframe').contentWindow, pick=frame.CableFlowWorkspace.pickRack, element=s=>frame.document.querySelector(s);
        pick('R2');element('#visual-reference').click();pick('R4');element('#visual-copy-target').click();
        await wait(()=>element('#visual-review-template'),'peer review');
        if(element('[data-peer="sw1"]').value!=='sw3'||element('[data-peer="sw2"]').value!=='sw4')throw Error('wrong suggested switches');
        element('[data-pick-peer="sw1"]').click();pick('R1');element('[data-choose-peer="sw1"]').click();
        mode('overlay').click();await wait(()=>active('overlay'),'attach with draft');
        mode('window').click();await wait(()=>active('window'),'detach with draft');
        if($('iframe').contentWindow!==frame||element('[data-peer="sw1"]').value!=='sw1'||element('[data-peer="sw2"]').value!=='sw4'||
          frame.CableFlowWorkspace.selection().target!=='R4')throw Error('lost peer override or draft');
        key(frame.document,'F7');
      }else{
        mode('overlay').click();await wait(()=>active('overlay'),'return to overlay');
        $('#modal').showModal();key(document,'Escape');
        await new Promise(r=>setTimeout(r,120));
        if(document.documentElement.hasAttribute('data-console-hidden'))throw Error('Esc escaped a dialog');
        $('#modal').close();key(document,'Escape');
      }
      await wait(()=>document.documentElement.hasAttribute('data-console-hidden'),'hidden');
      await fetch('/done');
    });
    """;
}
