module ReviewedRelease

open System.Text.Json
open System.Text.RegularExpressions

let private require condition message = if not condition then invalidOp message
let private field (name:string) (item:JsonElement) = item.GetProperty(name)
let private text name item = (field name item).GetString()

let private execute run executable args failure =
    let result:BuildProcess.Result = run (BuildProcess.create executable args)
    require (result.exitCode = 0) failure
    result.standardOutput.Trim()

let latest run repo (release:string) revision =
    require (Regex.IsMatch(release, @"\A[1-9][0-9]*:[1-9][0-9]*\z")) "Expected release run_id:attempt."
    // Reruns keep their original position in the run list. Compare attempt starts across all pages.
    let history = execute run "gh" [ "api"; "--paginate"; "--slurp"; $"repos/{repo}/actions/workflows/deploy-staging.yml/runs?per_page=100" ] "Cannot read staging history."
    use pages = JsonDocument.Parse(history)
    let runs =
        pages.RootElement.EnumerateArray()
        |> Seq.collect (fun page -> (field "workflow_runs" page).EnumerateArray())
        |> Seq.filter (fun job -> text "head_branch" job = "main")
        |> Seq.toArray
    require (runs.Length > 0) "No main staging run."
    require (runs |> Array.forall (fun job -> text "status" job = "completed")) "A staging attempt is pending or running."
    let started job = (field "run_started_at" job).GetDateTimeOffset()
    let job = Array.maxBy started runs
    require (runs |> Array.filter (fun other -> started other = started job) |> Array.length = 1) "Ambiguous latest staging attempt."
    let id = (field "id" job).GetRawText()
    let attempt = (field "run_attempt" job).GetRawText()
    require (release = $"{id}:{attempt}") "Staging has changed. Review the latest run and attempt."
    require (text "conclusion" job = "success") "The latest staging attempt did not succeed."
    require (text "full_name" (field "repository" job) = repo && text "full_name" (field "head_repository" job) = repo
             && text "path" job = ".github/workflows/deploy-staging.yml" && text "event" job = "push") "Untrusted staging workflow."
    require (text "head_sha" job = revision) "Staging does not match the dispatch commit."
    id, attempt

let checkMain run repo revision =
    let head = execute run "gh" [ "api"; $"repos/{repo}/git/ref/heads/main"; "--jq"; ".object.sha" ] "Cannot read main HEAD."
    require (head = revision) "Main advanced. Review staging again."

let liveImage run project deployment containers name =
    let args = [ "env"; "run"; $"meiermade/{project}/dev"; "--"; "kubectl"; "get"; "deployment"; deployment; "-n"; $"{project}-dev"; "-o"; "json" ]
    use document = JsonDocument.Parse(execute run "pulumi" args $"Cannot read staging deployment {deployment}.")
    let root = document.RootElement
    let spec, status = field "spec" root, field "status" root
    let count key item = (field key item).GetInt64()
    let desired = count "replicas" spec
    require (desired > 0L && count "observedGeneration" status = count "generation" (field "metadata" root)
             && [ "replicas"; "updatedReplicas"; "readyReplicas"; "availableReplicas" ] |> List.forall (fun key -> count key status = desired))
        $"Staging deployment {deployment} is not fully ready."
    let pod = spec |> field "template" |> field "spec"
    (field containers pod).EnumerateArray() |> Seq.filter (fun c -> text "name" c = name) |> Seq.exactlyOne |> text "image"
