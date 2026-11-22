using System.Text.Json;

/// <summary>
/// Lažni kubectl: isti izvršni fajl, drugačiji argumenti. KubectlService ga pokreće kao "kubectl" i dobija JSON
/// kakav pravi kubectl vraća (pod sa CrashLoopBackOff, Terminating, Pending, Completed, čvor sa SchedulingDisabled...).
/// </summary>
public static class KubectlStub
{
    public static bool IsStubCall(string[] args) => args.Length > 0 && (args[0] == "config" || args[0] == "--context");

    private static string Ago(TimeSpan span) => DateTime.UtcNow.Subtract(span).ToString("yyyy-MM-ddTHH:mm:ssZ");

    public static int Run(string[] args)
    {
        if (args[0] == "config")
        {
            if (args.Contains("get-contexts"))
            {
                Console.Out.Write("dev\nprod\nbroken\n");
                return 0;
            }

            if (args.Contains("current-context"))
            {
                // KUBECONFIG mora stići u okruženju: ime fajla se vraća kao deo konteksta
                Console.Out.Write("prod-" + Path.GetFileName(Environment.GetEnvironmentVariable("KUBECONFIG") ?? "bez-kubeconfig"));
                return 0;
            }
        }

        var context = args[1];
        if (context == "broken")
        {
            Console.Error.Write("E1115 20:27:12.938201    3277 memcache.go:265] \"Unhandled Error\" err=\"couldn't get current server API group list\"\n");
            Console.Error.Write("Unable to connect to the server: dial tcp 127.0.0.1:6443: connect: connection refused\n");
            return 1;
        }

        if (args.Contains("pods")) Console.Out.Write(Pods());
        else if (args.Contains("nodes")) Console.Out.Write(Nodes());
        return 0;
    }

    private static string Pods() => JsonSerializer.Serialize(new
    {
        items = new object[]
        {
            new
            {
                metadata = new { name = "api-1", @namespace = "default", creationTimestamp = Ago(TimeSpan.FromDays(3.5)) },
                spec = new { nodeName = "n1", containers = new[] { new { name = "api" } } },
                status = new { phase = "Running", containerStatuses = new object[] { new { ready = true, restartCount = 0 } } },
            },
            new
            {
                metadata = new { name = "web-2", @namespace = "default", creationTimestamp = Ago(TimeSpan.FromHours(5)) },
                spec = new { nodeName = "n1", containers = new[] { new { name = "web" }, new { name = "sidecar" } } },
                status = new
                {
                    phase = "Running",
                    containerStatuses = new object[]
                    {
                        new { ready = true, restartCount = 3 },
                        new { ready = false, restartCount = 1, state = new { waiting = new { reason = "CrashLoopBackOff" } } },
                    },
                },
            },
            new
            {
                metadata = new { name = "job-3", @namespace = "batch", creationTimestamp = Ago(TimeSpan.FromMinutes(40)) },
                spec = new { nodeName = "n2", containers = new[] { new { name = "job" } } },
                status = new { phase = "Succeeded", containerStatuses = new object[] { new { ready = false, restartCount = 0, state = new { terminated = new { reason = "Completed" } } } } },
            },
            new
            {
                metadata = new { name = "dying-4", @namespace = "kube-system", creationTimestamp = Ago(TimeSpan.FromSeconds(30)), deletionTimestamp = Ago(TimeSpan.FromSeconds(5)) },
                spec = new { nodeName = "n1", containers = new[] { new { name = "x" } } },
                status = new { phase = "Running", containerStatuses = new object[] { new { ready = true, restartCount = 0 } } },
            },
            new
            {
                metadata = new { name = "pending-5", @namespace = "default", creationTimestamp = Ago(TimeSpan.FromMinutes(4)) },
                spec = new { containers = new[] { new { name = "p" } } },
                status = new { phase = "Pending" },
            },
            new
            {
                metadata = new { name = "evicted-6", @namespace = "default", creationTimestamp = Ago(TimeSpan.FromDays(1)) },
                spec = new { nodeName = "n2", containers = new[] { new { name = "e" } } },
                status = new { phase = "Failed", reason = "Evicted" },
            },
        },
    });

    private static string Nodes() => JsonSerializer.Serialize(new
    {
        items = new object[]
        {
            new
            {
                metadata = new { name = "n2", creationTimestamp = Ago(TimeSpan.FromDays(40)), labels = new Dictionary<string, string> { ["node-role.kubernetes.io/worker"] = "" } },
                spec = new { unschedulable = true },
                status = new { conditions = new[] { new { type = "Ready", status = "True" } }, nodeInfo = new { kubeletVersion = "v1.31.4" } },
            },
            new
            {
                metadata = new { name = "n1", creationTimestamp = Ago(TimeSpan.FromDays(40)), labels = new Dictionary<string, string> { ["node-role.kubernetes.io/control-plane"] = "", ["node-role.kubernetes.io/etcd"] = "", ["kubernetes.io/os"] = "linux" } },
                spec = new { },
                status = new { conditions = new[] { new { type = "Ready", status = "True" } }, nodeInfo = new { kubeletVersion = "v1.32.2" } },
            },
            new
            {
                metadata = new { name = "n3", creationTimestamp = Ago(TimeSpan.FromHours(3)) },
                spec = new { },
                status = new { conditions = new[] { new { type = "Ready", status = "False" } }, nodeInfo = new { kubeletVersion = "v1.32.2" } },
            },
            new
            {
                metadata = new { name = "n4", creationTimestamp = Ago(TimeSpan.FromMinutes(2)) },
                spec = new { },
                status = new { },
            },
        },
    });
}
