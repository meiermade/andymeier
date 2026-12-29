module StagingAcceptance

open System.IO
open System.Text.RegularExpressions

let select run release revision =
    let repo = "meiermade/andymeier"
    let runId, attempt = ReviewedRelease.latest run repo release revision
    let scratch = Directory.CreateTempSubdirectory("blog-acceptance-")
    try
        let download = BuildProcess.create "gh" [ "run"; "download"; runId; "--repo"; repo; "--name"; $"accepted-digest-{attempt}"; "--dir"; scratch.FullName ]
        if (run download).exitCode <> 0 then invalidOp "Cannot download the reviewed Blog receipt."
        let file = FileInfo(Path.Combine(scratch.FullName, "digest.txt"))
        if not file.Exists || file.Length > 128L then invalidOp "Missing or oversized Blog receipt."
        let digest = File.ReadAllText(file.FullName).TrimEnd('\n')
        if not (Regex.IsMatch(digest, @"\Asha256:[0-9a-f]{64}\z")) then invalidOp "Invalid staging digest."
        let image = ReviewedRelease.liveImage run "andymeier" "app" "initContainers" "app"
        if not (image.EndsWith("/andymeier-blog@" + digest, System.StringComparison.Ordinal)) then
            invalidOp "Staging Blog image differs from the reviewed release."
        ReviewedRelease.checkMain run repo revision
        // A same-commit rerun can queue while we read the deployment.
        ReviewedRelease.latest run repo release revision |> ignore
        digest
    finally
        scratch.Delete(true)
