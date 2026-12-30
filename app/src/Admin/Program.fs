module AndyMeier.Admin.Program

open System
open System.Net.Http
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Hosting
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Hosting
open Giraffe
open AndyMeier.Domain

let private required name =
    match Environment.GetEnvironmentVariable(name) with
    | v when String.IsNullOrWhiteSpace v -> invalidOp $"Missing {name}"
    | v -> v

let private accessConfig local : Access.Config =
    if local then
        { Issuer = "http://127.0.0.1:5391"
          AdminAudience = "local-admin"
          ApiAudience = "local-api"
          AdminHost = "127.0.0.1:5391"
          ApiHost = "127.0.0.1:5392"
          ReaderSubject = None }
    else
        let issuer = required "CF_ACCESS_ISSUER"
        if not (Text.RegularExpressions.Regex.IsMatch(issuer, @"\Ahttps://[a-z0-9-]+\.cloudflareaccess\.com\z")) then
            invalidOp "Expected a Cloudflare Access team origin."
        { Issuer = issuer
          AdminAudience = required "CF_ACCESS_ADMIN_AUD"
          ApiAudience = required "CF_ACCESS_API_AUD"
          AdminHost = "admin.andymeier.net"
          ApiHost = "api.andymeier.net"
          ReaderSubject = Some (required "BLOG_SERVICE_ACCOUNT_ID") }

[<EntryPoint>]
let main args =
    let builder = WebApplication.CreateBuilder(args)
    let local = builder.Environment.IsDevelopment()
    if local then builder.WebHost.UseUrls("http://127.0.0.1:5393") |> ignore
    let config = accessConfig local
    builder.Services.AddGiraffe() |> ignore
    use client = new HttpClient(new HttpClientHandler(AllowAutoRedirect = false), Timeout = TimeSpan.FromSeconds(10.))
    Access.configure builder.Services client config
    use store = PeptideLog.openStore (required "ADMIN_DATABASE")
    store.Storage.ApplyAllConfiguredChangesToDatabaseAsync().GetAwaiter().GetResult()
    let app = builder.Build()
    let service = AndyMeier.Application.PeptideLog.create store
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
            if not local then ctx.Request.Scheme <- "https"
            next.Invoke(ctx)) |> ignore
    app.UseWhen((fun ctx -> ctx.Request.Host.Value = config.AdminHost), fun browser ->
        browser.UseStaticFiles() |> ignore) |> ignore
    app.UseGiraffe(Handler.routes config service)
    app.Run()
    0
