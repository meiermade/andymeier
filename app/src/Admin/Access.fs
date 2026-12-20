module AndyMeier.Admin.Access

open System
open System.Security.Claims
open System.Threading.Tasks
open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authentication.Cookies
open Microsoft.AspNetCore.Authentication.OpenIdConnect
open Microsoft.AspNetCore.Authentication.JwtBearer
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.DependencyInjection
open AndyMeier.Application.PeptideLog

type Config =
    { ClientId: string
      ClientSecret: string
      ReaderSubject: string
      AdminHost: string
      ApiHost: string }

let private value (principal: ClaimsPrincipal) name = principal.FindFirstValue(name)

// Only call with principals authenticated by the Google handlers, never forwarded headers.
let isOwner principal =
    value principal "hd" = "meiermade.com"
    && value principal "email" = "andrew@meiermade.com"
    && String.Equals(value principal "email_verified", "true", StringComparison.OrdinalIgnoreCase)
    && not (String.IsNullOrWhiteSpace(value principal "sub"))

let apiRole config (principal: ClaimsPrincipal) =
    let audiences = principal.FindAll("aud") |> Seq.map _.Value |> Seq.toList
    match audiences with
    | [aud] when aud = config.ClientId && isOwner principal -> Some Admin
    | [aud] when aud = $"https://{config.ApiHost}" && value principal "sub" = config.ReaderSubject -> Some Reader
    | _ -> None

let configure (services: IServiceCollection) config =
    services.AddAntiforgery(fun options ->
        options.Cookie.Name <- "__Host-log-csrf"
        options.Cookie.SecurePolicy <- CookieSecurePolicy.Always) |> ignore
    services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(fun options ->
            options.Cookie.Name <- "__Host-log-session"
            options.Cookie.SecurePolicy <- CookieSecurePolicy.Always
            options.ExpireTimeSpan <- TimeSpan.FromHours(8.)
            options.SlidingExpiration <- false)
        .AddOpenIdConnect(fun options ->
            options.Authority <- "https://accounts.google.com"
            options.ClientId <- config.ClientId
            options.ClientSecret <- config.ClientSecret
            options.ResponseType <- "code"
            options.UsePkce <- true
            options.MapInboundClaims <- false
            options.Scope.Clear()
            options.Scope.Add("openid")
            options.Scope.Add("email")
            options.Events.OnTokenValidated <- fun context ->
                if not (isOwner context.Principal) then context.Fail("Not authorized")
                Task.CompletedTask
            options.Events.OnRemoteFailure <- fun context ->
                context.HandleResponse()
                context.Response.StatusCode <- 403
                Task.CompletedTask)
        .AddJwtBearer(fun options ->
            options.Authority <- "https://accounts.google.com"
            options.MapInboundClaims <- false
            options.TokenValidationParameters.ValidAudiences <- [ config.ClientId; $"https://{config.ApiHost}" ]
            options.TokenValidationParameters.IgnoreTrailingSlashWhenValidatingAudience <- false
            options.IncludeErrorDetails <- false)
    |> ignore
