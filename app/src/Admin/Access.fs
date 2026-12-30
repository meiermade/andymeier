module AndyMeier.Admin.Access

open System
open System.Net.Http
open System.Security.Claims
open System.Threading.Tasks
open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authentication.JwtBearer
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.DependencyInjection
open Microsoft.IdentityModel.Protocols
open Microsoft.IdentityModel.Protocols.OpenIdConnect
open Microsoft.IdentityModel.Tokens
open AndyMeier.Application.PeptideLog

type Config =
    { Issuer: string
      AdminAudience: string
      ApiAudience: string
      AdminHost: string
      ApiHost: string
      ReaderSubject: string option }

let userRole (principal: ClaimsPrincipal) =
    if String.IsNullOrWhiteSpace(principal.FindFirstValue("sub")) then None
    else
        match principal.FindFirstValue("email") with
        | "andrew@meiermade.com" -> Some Admin
        | "benji@meiermade.com" | "minnie@meiermade.com" -> Some Reader
        | _ -> None

let private keys (issuer: string) (client: HttpClient) =
    let retriever =
        { new IConfigurationRetriever<OpenIdConnectConfiguration> with
            member _.GetConfigurationAsync(address, http, ct) = task {
                let! document = http.GetDocumentAsync(address, ct)
                let config = OpenIdConnectConfiguration(Issuer = issuer)
                for key in JsonWebKeySet(document).GetSigningKeys() do config.SigningKeys.Add key
                return config
            } }
    let http = HttpDocumentRetriever(client, RequireHttps = not (issuer.StartsWith("http://127.0.0.1:", StringComparison.Ordinal)))
    ConfigurationManager<OpenIdConnectConfiguration>(issuer + "/cdn-cgi/access/certs", retriever, http)

let configure (services: IServiceCollection) (client: HttpClient) config =
    if config.AdminAudience = config.ApiAudience then invalidOp "Admin and API require separate Access audiences."
    services.AddAntiforgery(fun options ->
        if config.ReaderSubject.IsSome then
            options.Cookie.Name <- "__Host-log-csrf"
            options.Cookie.SecurePolicy <- CookieSecurePolicy.Always) |> ignore
    let auth = services.AddAuthentication()
    let manager = keys config.Issuer client
    for scheme, audience in [ "AdminAccess", config.AdminAudience; "ApiAccess", config.ApiAudience ] do
        auth.AddJwtBearer(scheme, fun options ->
            options.MapInboundClaims <- false
            options.IncludeErrorDetails <- false
            options.ConfigurationManager <- manager
            options.TokenValidationParameters <- TokenValidationParameters(
                ValidIssuer = config.Issuer, ValidAudience = audience,
                ValidAlgorithms = [| SecurityAlgorithms.RsaSha256 |], ValidateIssuerSigningKey = true,
                IgnoreTrailingSlashWhenValidatingAudience = false, ClockSkew = TimeSpan.FromSeconds(30.))
            options.Events.OnMessageReceived <- fun ctx ->
                let header = ctx.Request.Headers["Cf-Access-Jwt-Assertion"]
                if header.Count = 1 && not (String.IsNullOrWhiteSpace header[0]) && header[0].Length <= 8192 then
                    ctx.Token <- header[0]
                else ctx.NoResult() // Never fall back to the Authorization header for a user.
                Task.CompletedTask) |> ignore
    if config.ReaderSubject.IsSome then
        auth.AddJwtBearer("Blog", fun options ->
            options.Authority <- "https://accounts.google.com"
            options.Audience <- $"https://{config.ApiHost}"
            options.MapInboundClaims <- false
            options.TokenValidationParameters.IgnoreTrailingSlashWhenValidatingAudience <- false
            options.IncludeErrorDetails <- false) |> ignore

type Decision = Unauthenticated | Denied | Granted of Role

let authorizeUser isApi principal =
    match userRole principal with
    | Some Admin -> Granted Admin
    | Some Reader when isApi -> Granted Reader
    | _ -> Denied

let authenticate config isApi (ctx: HttpContext) = task {
    let assertion = ctx.Request.Headers.ContainsKey("Cf-Access-Jwt-Assertion")
    let blog = isApi && not assertion && config.ReaderSubject.IsSome
    let scheme = if blog then "Blog" elif isApi then "ApiAccess" else "AdminAccess"
    let! auth = ctx.AuthenticateAsync(scheme)
    if not auth.Succeeded then return Unauthenticated
    else
        ctx.User <- auth.Principal
        if blog then
            let subject = auth.Principal.FindFirstValue("sub")
            return if config.ReaderSubject = Some subject then Granted Reader else Denied
        else return authorizeUser isApi auth.Principal
}
