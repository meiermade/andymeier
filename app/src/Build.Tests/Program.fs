module Build.Tests.Program

open Expecto
open System
open System.Collections.Generic
open System.Diagnostics
open System.IO
open System.Net
open System.Net.Http
open System.Threading.Tasks

let private packageJson = """{"devDependencies":{"@playwright/test":"1.62.1"}}"""
let private image = "mcr.microsoft.com/playwright:v1.62.1-noble@sha256:abc123"
let private accepted = """{"ok":1,"request_id":"sample1","nodes":{"de2.node.check-host.net":["de","Germany","Langen"],"de4.node.check-host.net":["de","Germany","Frankfurt"],"us1.node.check-host.net":["us","USA","Los Angeles"]}}"""
let private results de2 de4 us =
    sprintf """{"de2.node.check-host.net":%s,"de4.node.check-host.net":%s,"us1.node.check-host.net":%s}""" de2 de4 us
let private row status = $"[[1,0.1,\"response\",{status}]]"
let private optIn = results (row "200") (row "\"200\"") (row "\"409\"")
let private defaultOn = results (row "409") (row "\"409\"") (row "200")

type private ProbeHandler(responses:(HttpStatusCode * string) list) =
    inherit HttpMessageHandler()
    let pending = Queue<HttpStatusCode * string>(responses)
    let requests = ResizeArray<Uri>()
    let requestTimes = ResizeArray<int64>()
    member _.Requests = requests |> Seq.toList
    member _.RequestGaps =
        requestTimes |> Seq.pairwise |> Seq.map (fun (first, second) -> Stopwatch.GetElapsedTime(first, second))
    override _.SendAsync(request, _) =
        requestTimes.Add(Stopwatch.GetTimestamp())
        Expect.equal request.Method HttpMethod.Get "probes are read-only"
        Expect.isNull request.Headers.Authorization "no credentials sent to the probe service"
        Expect.isFalse (request.Headers.Contains "CF-IPCountry") "no forged country header"
        Expect.equal request.RequestUri.Host "check-host.net" "only the documented probe API"
        requests.Add request.RequestUri
        let status, body = pending.Dequeue()
        Task.FromResult(new HttpResponseMessage(status, Content = new StringContent(body)))

let browserE2ETests =
    testList "Browser E2E build automation" [
        test "requires the Playwright image to match the package version" {
            let version = BrowserE2E.playwrightPackageVersion packageJson
            Expect.equal version "1.62.1" "package version"
            BrowserE2E.verifyPlaywrightImage version image
            Expect.throws
                (fun () -> BrowserE2E.verifyPlaywrightImage version "mcr.microsoft.com/playwright:v1.61.0-noble")
                "mismatched image"
        }

        test "builds the complete production image without publishing it" {
            let command = BrowserE2E.buildImageCommand "/repo" "andymeier-e2e:test"
            Expect.equal command.executable "docker" "real production container build"
            Expect.equal command.workingDirectory "/repo" "Dockerfile and context resolve from the repository"
            Expect.containsAll command.arguments [ "build"; "--tag"; "andymeier-e2e:test"; "--file"; "app/Dockerfile"; "app" ] "complete image recipe"
            Expect.isFalse (command.arguments |> List.contains "--target") "does not stop at an intermediate stage"
            Expect.isFalse (command.arguments |> List.contains "--push") "acceptance does not publish an image"
        }

        test "plans a pinned deployed Playwright container" {
            let command =
                BrowserE2E.playwrightCommand
                    "/repo/e2e"
                    image
                    "https://andymeier.dev"
                    "deployed"
                    (Some BrowserE2E.AnalyticsMode.DefaultOn)
                    "true"
                    None

            Expect.equal command.executable "docker" "container runtime"
            Expect.equal command.workingDirectory "/repo/e2e" "E2E directory"
            Expect.containsAll
                command.arguments
                [ "--rm"
                  "--init"
                  "--ipc=host"
                  "CI=true"
                  "E2E_ANALYTICS_ENABLED=true"
                  "E2E_SCOPE=deployed"
                  "SITE_E2E_BASE_URL=https://andymeier.dev"
                  "E2E_EXPECTED_ANALYTICS_MODE=default-on"
                  image
                  "npm"; "test"
                  "--project=firefox"
                  "--retries=0" ]
                "pinned production browser plan"
            Expect.isFalse (command.arguments |> List.contains "playwright") "does not install or invoke a global Playwright CLI"
        }

        test "candidate acceptance uses the production image and loopback in both analytics modes" {
            for enabled in [ "false"; "true" ] do
                let server = BrowserE2E.localServerCommand "andymeier-e2e:test" "candidate" "http://127.0.0.1:5051" enabled
                let browser = BrowserE2E.playwrightCommand "/repo/e2e" image "http://127.0.0.1:5000" "local" None enabled (Some "candidate")
                Expect.equal server.executable "docker" "server comes from the built image, not dotnet run"
                Expect.equal (List.last server.arguments) "andymeier-e2e:test" "both modes use the same image"
                Expect.containsAll server.arguments [ "--publish"; "127.0.0.1:5051:5000"; "ASPNETCORE_ENVIRONMENT=Production"; "PUBLIC_OTEL_EXPORTER_OTLP_ENDPOINT=https://otel.test"; $"ANALYTICS_ENABLED={enabled}" ] "explicit production container configuration"
                Expect.containsAll browser.arguments [ "--network"; "container:candidate"; "SITE_E2E_BASE_URL=http://127.0.0.1:5000"; $"E2E_ANALYTICS_ENABLED={enabled}" ] "browser reaches that container over loopback"
        }

        test "production explicitly enables browser analytics without changing server export" {
            let root = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "../../.."))
            let deployment = File.ReadAllText(Path.Combine(root, "pulumi/src/k8s/deployment.ts"))
            Expect.stringContains deployment "{ name: 'ANALYTICS_ENABLED', value: 'true' }" "production opt-in is deliberate"
            Expect.stringContains deployment "{ name: 'OTEL_EXPORTER_OTLP_ENDPOINT', value: config.openTelemetryConfig.endpoint }" "server export stays independent"
        }

        test "selects real German and US nodes for a public HTTPS policy check" {
            let url = RegionalAnalytics.checkUrl "https://andymeier.dev/" "opt-in"
            Expect.stringContains url "host=https%3A%2F%2Fandymeier.dev%2Fprivacy%2Fpolicy-check%2Fopt-in" "public URL"
            for node in [ "de2"; "de4"; "us1" ] do
                Expect.stringContains url $"node={node}.node.check-host.net" "explicit probe node"
            for site in [ "http://example.com"; "https://secret@example.com"; "https://example.com?token=secret"; "https://example.com#secret" ] do
                Expect.throws (fun () -> RegionalAnalytics.checkUrl site "opt-in" |> ignore) "rejects insecure or credential-bearing URLs"
            Expect.throws (fun () -> RegionalAnalytics.checkUrl "https://example.com" "unknown" |> ignore) "unknown policy mode"
        }

        test "requires the expected nodes to still be in the requested countries" {
            Expect.equal (RegionalAnalytics.acceptedRequest accepted) "sample1" "request ID"
            let missingNode = """{"ok":1,"request_id":"sample1","nodes":{"de4.node.check-host.net":["de","Germany","Frankfurt"],"us1.node.check-host.net":["us","USA","Los Angeles"]}}"""
            for invalid in [ missingNode; accepted.Replace("de2.node", "de1.node"); accepted.Replace("\"de\"", "\"us\""); accepted.Replace("\"ok\":1", "\"ok\":0"); accepted.Replace("sample1", "") ] do
                Expect.throws (fun () -> RegionalAnalytics.acceptedRequest invalid |> ignore) "cannot silently substitute geography or an invalid request"
        }

        test "requires positive and opposite-mode results and handles numeric or string statuses" {
            Expect.isTrue (RegionalAnalytics.resultsReady "opt-in" optIn) "Germany opts in and US rejects that expectation"
            Expect.isTrue (RegionalAnalytics.resultsReady "default-on" defaultOn) "US defaults on and Germany rejects that expectation"
            Expect.throws (fun () -> RegionalAnalytics.resultsReady "opt-in" defaultOn |> ignore) "wrong consent policy fails"
            Expect.throws (fun () -> RegionalAnalytics.resultsReady "opt-in" (results (row "200") (row "200") (row "200")) |> ignore) "an always-200 endpoint cannot pass"
        }

        test "pending, missing, malformed, and failed probes cannot pass" {
            Expect.isFalse (RegionalAnalytics.resultsReady "opt-in" (results "null" (row "200") (row "409"))) "pending is not success"
            for response in [ "{}"; results "[]" (row "200") (row "409"); results "[[0,0.1,\"Timeout\"]]" (row "200") (row "409"); results (row "500") (row "200") (row "409"); results (row "null") (row "200") (row "409") ] do
                Expect.throws (fun () -> RegionalAnalytics.resultsReady "opt-in" response |> ignore) "fails closed"
        }

        test "runs both regional checks through the HTTP boundary and paces requests" {
            use handler = new ProbeHandler([
                HttpStatusCode.OK, accepted
                HttpStatusCode.OK, results "null" (row "200") (row "409")
                HttpStatusCode.OK, optIn
                HttpStatusCode.OK, accepted
                HttpStatusCode.OK, defaultOn ])
            use client = new HttpClient(handler)
            (RegionalAnalytics.verify ignore client "https://andymeier.dev").GetAwaiter().GetResult()
            Expect.equal handler.Requests.Length 5 "one pending poll plus both checks"
            Expect.stringContains handler.Requests.[0].Query "opt-in" "first policy expectation"
            Expect.stringContains handler.Requests.[3].Query "default-on" "second policy expectation"
            for gap in handler.RequestGaps do
                Expect.isGreaterThanOrEqual gap (TimeSpan.FromMilliseconds 1900.) "pace first poll, repeated polls, and next-mode creation"
        }

        test "probe service unavailability fails verification rather than skipping geography" {
            use handler = new ProbeHandler([ HttpStatusCode.ServiceUnavailable, "unavailable" ])
            use client = new HttpClient(handler)
            let mutable failed = false
            try (RegionalAnalytics.verify ignore client "https://andymeier.dev").GetAwaiter().GetResult()
            with :? HttpRequestException -> failed <- true
            Expect.isTrue failed "provider failure propagates"
        }

        test "poll rate limiting is diagnosed and fails without retrying or logging bodies" {
            use handler = new ProbeHandler([ HttpStatusCode.OK, accepted; HttpStatusCode.TooManyRequests, "private response sentinel" ])
            use client = new HttpClient(handler)
            let logs = ResizeArray<string>()
            let mutable failed = false
            try (RegionalAnalytics.verify logs.Add client "https://andymeier.dev").GetAwaiter().GetResult()
            with :? HttpRequestException as error -> failed <- error.StatusCode = Nullable HttpStatusCode.TooManyRequests
            Expect.isTrue failed "429 propagates rather than passing or retrying"
            Expect.equal handler.Requests.Length 2 "one creation and one poll; no retry"
            Expect.contains logs "Regional probe API poll: HTTP 429; Retry-After=absent." "failed boundary identified"
            Expect.isFalse (logs |> Seq.exists (fun line -> line.Contains "private response sentinel")) "response body stays out of logs"
        }

        test "exhausted polling fails closed after the fixed attempt budget" {
            let pending = results "null" "null" "null"
            use handler = new ProbeHandler((HttpStatusCode.OK, accepted) :: List.replicate 20 (HttpStatusCode.OK, pending))
            use client = new HttpClient(handler)
            let mutable failure = ""
            try (RegionalAnalytics.verify ignore client "https://andymeier.dev").GetAwaiter().GetResult()
            with :? InvalidOperationException as error -> failure <- error.Message
            Expect.stringContains failure "did not finish within 20 polls" "incomplete geography is not a pass"
            Expect.equal handler.Requests.Length 21 "one request plus exactly twenty result polls"
        }

        test "still verifies the actual deployed browser runner country" {
            Expect.equal
                (BrowserE2E.countryFromEdgeTrace "colo=BOS\nloc=US\ntls=TLSv1.3\n")
                (Some "US")
                "edge location"
        }

        test "promotion uses only a successful staging attempt at the current main revision" {
            let revision = String('a', 40)
            let digest = "sha256:" + String('b', 64)
            let metadata = $$"""{"id":42,"run_attempt":2,"run_started_at":"2026-12-29T01:00:00Z","repository":{"full_name":"meiermade/andymeier"},"head_repository":{"full_name":"meiermade/andymeier"},"path":".github/workflows/deploy-staging.yml","event":"push","head_branch":"main","head_sha":"{{revision}}","status":"completed","conclusion":"success"}"""
            let mutable downloads = 0
            let mutable queueRerun = false
            let choose release liveDigest ready run main receipt =
                let mutable history = run
                let gh (command:BuildProcess.Command) : BuildProcess.Result =
                    let output =
                        match command.arguments with
                        | [ "api"; "--paginate"; "--slurp"; "repos/meiermade/andymeier/actions/workflows/deploy-staging.yml/runs?per_page=100" ] ->
                            $$"""[{"workflow_runs":[{{history}}]}]"""
                        | [ "env"; "run"; "meiermade/andymeier/dev"; "--"; "kubectl"; "get"; "deployment"; "app"; "-n"; "andymeier-dev"; "-o"; "json" ] ->
                            if queueRerun then history <- metadata.Replace("completed", "queued").Replace("\"run_attempt\":2", "\"run_attempt\":3")
                            $$$"""{"metadata":{"generation":2},"spec":{"replicas":1,"template":{"spec":{"initContainers":[{"name":"app","image":"registry/andymeier-blog@{{{liveDigest}}}"}] } } },"status":{"observedGeneration":2,"replicas":1,"updatedReplicas":1,"readyReplicas":{{{ready}}},"availableReplicas":1}}"""
                        | [ "run"; "download"; "42"; "--repo"; "meiermade/andymeier"; "--name"; "accepted-digest-2"; "--dir"; dir ] ->
                            downloads <- downloads + 1
                            if receipt <> "" then File.WriteAllText(Path.Combine(dir, "digest.txt"), receipt + "\n")
                            ""
                        | [ "api"; "repos/meiermade/andymeier/git/ref/heads/main"; "--jq"; ".object.sha" ] -> main
                        | args -> failtestf "Unexpected GitHub call: %A" args
                    { exitCode = 0; standardOutput = output; standardError = "" }
                StagingAcceptance.select gh release revision
            let select = choose "42:2" digest 1
            for stale in [ "42"; "42:1"; "42:0"; "42:2\n" ] do
                Expect.throws (fun () -> choose stale digest 1 metadata revision digest |> ignore) "unreviewed attempt"
            let newer = metadata.Replace("42", "41").Replace("01:00", "02:00")
            for other in [ newer; newer.Replace("completed", "queued"); newer.Replace("success", "failure"); metadata ] do
                Expect.throws (fun () -> select (metadata + "," + other) revision digest |> ignore) "superseded or ambiguous"
            Expect.equal downloads 0 "stale selections rejected before download"
            Expect.throws (fun () -> choose "42:2" (digest.Replace('b', 'c')) 1 metadata revision digest |> ignore) "Blog drifted"
            Expect.throws (fun () -> choose "42:2" digest 0 metadata revision digest |> ignore) "not ready"
            Expect.throws (fun () -> select metadata revision "" |> ignore) "missing receipt"
            Expect.equal (select metadata revision digest) digest "exact reviewed digest"
            for expected, wrong in [ "success", "failure"; "main", "Main"; "push", "pull_request"; "deploy-staging", "preview"; revision, String('c', 40); "meiermade/andymeier", "other/andymeier" ] do
                Expect.throws (fun () -> select (metadata.Replace(expected, wrong)) revision digest |> ignore) expected
            Expect.throws (fun () -> select metadata (String('c', 40)) digest |> ignore) "main advanced"
            for invalid in [ "latest"; digest + "\nextra=output"; digest.Replace('b', 'z') ] do
                Expect.throws (fun () -> select metadata revision invalid |> ignore) "invalid digest"
            queueRerun <- true
            Expect.throws (fun () -> select metadata revision digest |> ignore) "same-SHA rerun queued during live Blog check"
        }

        test "keeps browser and region orchestration out of workflows" {
            let root = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "../../.."))
            let deploy = File.ReadAllText(Path.Combine(root, ".github/workflows/deploy-production.yml"))
            let preview = File.ReadAllText(Path.Combine(root, ".github/workflows/preview.yml"))

            for workflow in [ deploy; preview ] do
                Expect.isFalse (workflow.Contains("playwright install", StringComparison.Ordinal)) "browser downloads are absent"
                Expect.isFalse (workflow.Contains("npx playwright", StringComparison.Ordinal)) "Playwright CLI scripting is absent"
                Expect.isFalse (workflow.Contains("Install Tor", StringComparison.Ordinal)) "Tor installation is absent"
                Expect.isFalse (workflow.Contains("cdn-cgi/trace", StringComparison.Ordinal)) "location scripting is absent"

            let e2eJob = deploy.Substring(deploy.IndexOf("  e2e:", StringComparison.Ordinal))
            Expect.isFalse (e2eJob.Contains("Authenticate Pulumi", StringComparison.Ordinal)) "E2E no longer loads cloud credentials"
            Expect.isFalse (e2eJob.Contains("id-token: write", StringComparison.Ordinal)) "E2E needs no identity token"
            Expect.stringContains deploy "./fake.sh VerifyPublishedAnalytics" "deploy delegates to Build"
            Expect.stringContains preview "./fake.sh TestE2E" "preview delegates to Build"
        }
    ]

let localWatchTests =
    testList "Local Watch configuration" [
        test "keeps one stable target and ownership record across worktrees" {
            Expect.equal LocalWatch.defaultUrl "http://127.0.0.1:5390" "reserved site URL"
            Expect.equal LocalWatch.defaultPort 5390 "reserved site port"
            Expect.equal (Path.GetFileName (LocalWatch.watcherPidFile "watch")) "andymeier-watch.pid" "one Watch target"
        }
        test "parses ownership records without losing the exact start identity" {
            for identity in [ "utc:639245672027002926"; "linux:boot-id:123456" ] do
                let ownership:LocalWatch.Ownership = { pid = 123; startIdentity = identity }
                Expect.equal (LocalWatch.formatOwnership ownership |> LocalWatch.parseOwnership) (Some ownership) "round trip"
            for malformed in [ ""; "junk"; "123"; "-1|start"; "0|start"; "2147483648|start"; "123|"; "123|start|extra" ] do
                Expect.isNone (LocalWatch.parseOwnership malformed) "malformed record ignored"
        }
    ]

[<EntryPoint>]
let main args = runTestsWithCLIArgs [] args (testList "Build" [ browserE2ETests; localWatchTests ])
