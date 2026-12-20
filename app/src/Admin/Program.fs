module AndyMeier.Admin.Program

open System
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.Hosting
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Hosting
open Giraffe
open AndyMeier.Domain

let configure (app: WebApplication) (config: Access.Config) service =
    app.Use(fun (ctx: HttpContext) (next: RequestDelegate) ->
        ctx.Response.Headers.CacheControl <- "private, no-store"
        ctx.Response.Headers["X-Robots-Tag"] <- "noindex, nofollow"
        ctx.Response.Headers.ContentSecurityPolicy <- "default-src 'self'; frame-ancestors 'none'; form-action 'self'; base-uri 'none'"
        ctx.Response.Headers["Referrer-Policy"] <- "no-referrer"
        if ctx.Request.Path = PathString "/health" then ctx.Response.WriteAsync("Healthy")
        elif ctx.Request.Host.Value <> config.AdminHost && ctx.Request.Host.Value <> config.ApiHost then
            ctx.Response.StatusCode <- 404
            System.Threading.Tasks.Task.CompletedTask
        else
            // The hosted listener is reachable only through the HTTPS tunnel.
            if not (app.Environment.IsDevelopment()) then ctx.Request.Scheme <- "https"
            next.Invoke(ctx)) |> ignore
    app.UseWhen((fun ctx -> ctx.Request.Host.Value = config.AdminHost), fun browser ->
        browser.UseStaticFiles().UseAuthentication() |> ignore) |> ignore
    app.UseGiraffe(Handler.routes config service)

[<EntryPoint>]
let main args =
    let builder = WebApplication.CreateBuilder(args)
    let required key =
        match Environment.GetEnvironmentVariable(key) with
        | v when String.IsNullOrWhiteSpace v -> invalidOp $"Missing {key}"
        | v -> v
    let local = builder.Environment.IsDevelopment()
    if local then builder.WebHost.UseUrls("https://localhost:5391", "https://localhost:5392") |> ignore
    let config: Access.Config =
        { ClientId = required "GOOGLE_CLIENT_ID"
          ClientSecret = required "GOOGLE_CLIENT_SECRET"
          ReaderSubject = required "BLOG_SERVICE_ACCOUNT_ID"
          AdminHost = if local then "localhost:5391" else "admin.andymeier.net"
          ApiHost = if local then "localhost:5392" else "api.andymeier.net" }
    builder.Services.AddGiraffe() |> ignore
    Access.configure builder.Services config
    use store = PeptideLog.openStore (required "ADMIN_DATABASE")
    store.Storage.ApplyAllConfiguredChangesToDatabaseAsync().GetAwaiter().GetResult()
    let app = builder.Build()
    configure app config (AndyMeier.Application.PeptideLog.create store)
    app.Run()
    0
