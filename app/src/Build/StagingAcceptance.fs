module StagingAcceptance

open System.IO
open System.Text.Json
open System.Text.RegularExpressions

let select run (runId:string) revision =
    if not (Regex.IsMatch(runId, @"\A[1-9][0-9]*\z")) then invalidOp "Expected a numeric staging run ID."
    let gh args = (BuildProcess.create "gh" args |> BuildProcess.runChecked run).standardOutput.Trim()
    let repo = "meiermade/andymeier"
    use metadata = JsonDocument.Parse(gh [ "api"; $"repos/{repo}/actions/runs/{runId}" ])
    let job = metadata.RootElement
    let field (name:string) = job.GetProperty(name).GetString()
    let repository (name:string) = job.GetProperty(name).GetProperty("full_name").GetString()
    let attempt = job.GetProperty("run_attempt").GetInt32()
    if job.GetProperty("id").GetRawText() <> runId || attempt < 1
       || repository "repository" <> repo || repository "head_repository" <> repo
       || field "path" <> ".github/workflows/deploy-staging.yml"
       || field "event" <> "push" || field "head_branch" <> "main" || field "head_sha" <> revision
       || field "status" <> "completed" || field "conclusion" <> "success" then
        invalidOp "Select a successful staging push for this main revision."

    let scratch = Directory.CreateTempSubdirectory("blog-acceptance-")
    try
        gh [ "run"; "download"; runId; "--repo"; repo; "--name"; $"accepted-digest-{attempt}"; "--dir"; scratch.FullName ] |> ignore
        let file = FileInfo(Path.Combine(scratch.FullName, "digest.txt"))
        if file.Length <> 72L then invalidOp "Expected one staging digest."
        let digest = File.ReadAllText(file.FullName).TrimEnd('\n')
        if not (Regex.IsMatch(digest, @"\Asha256:[0-9a-f]{64}\z")) then invalidOp "Invalid staging digest."
        if gh [ "api"; $"repos/{repo}/git/ref/heads/main"; "--jq"; ".object.sha" ] <> revision then
            invalidOp "Main advanced. Review the new staging deployment before promotion."
        digest
    finally
        scratch.Delete(true)
