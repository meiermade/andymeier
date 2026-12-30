module AdminTests

open System
open System.IdentityModel.Tokens.Jwt
open System.Net.Http
open System.Security.Claims
open System.Security.Cryptography
open System.Text.Json
open System.Threading.Tasks
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.DependencyInjection
open Microsoft.IdentityModel.Tokens
open Expecto
open AndyMeier.Admin.Access
open AndyMeier.Application.PeptideLog

let private principal (claims: (string * string) list) =
    claims |> List.map (fun (key, value) -> Claim(key, value))
    |> fun values -> ClaimsPrincipal(ClaimsIdentity(values, "test"))

[<Tests>]
let tests =
    testList "personal data" [
        test "only the owner can access the Admin UI or write via the API" {
            for email, ui, api in [
                "andrew@meiermade.com", Granted Admin, Granted Admin
                "benji@meiermade.com", Denied, Granted Reader
                "minnie@meiermade.com", Denied, Granted Reader
                "other@meiermade.com", Denied, Denied
                "andrew@example.com", Denied, Denied
            ] do
                let user = principal [ "sub", "access-user"; "email", email ]
                Expect.equal (authorizeUser false user) ui email
                Expect.equal (authorizeUser true user) api email
        }
        testCaseTask "only signed, current assertions for the correct Access application authorize requests" <| fun () -> task {
            use rsa = RSA.Create(2048)
            let key = RsaSecurityKey(rsa, KeyId = "test")
            let jwks = JsonSerializer.Serialize({| keys = [| JsonWebKeyConverter.ConvertFromRSASecurityKey(RsaSecurityKey(rsa.ExportParameters(false), KeyId = "test")) |] |})
            use client = new HttpClient({ new HttpMessageHandler() with
                override _.SendAsync(_, _) = Task.FromResult(new HttpResponseMessage(Content = new StringContent(jwks))) })
            let config =
                { Issuer = "https://test.cloudflareaccess.com"; AdminAudience = "admin"; ApiAudience = "api"
                  AdminHost = "admin.test"; ApiHost = "api.test"; ReaderSubject = None }
            let services = ServiceCollection()
            services.AddLogging() |> ignore
            configure services client config
            use provider = services.BuildServiceProvider()
            let issue issuer audience expires =
                let claims = [Claim("sub", "owner"); Claim("email", "andrew@meiermade.com")]
                let credentials = SigningCredentials(key, SecurityAlgorithms.RsaSha256)
                JwtSecurityToken(issuer, audience, claims, Nullable(), Nullable expires, credentials)
                |> JwtSecurityTokenHandler().WriteToken
            let check isApi (header: string) (token: string) expected = task {
                use scope = provider.CreateScope()
                let ctx = DefaultHttpContext(RequestServices = scope.ServiceProvider)
                ctx.Request.Headers[header] <- Microsoft.Extensions.Primitives.StringValues(token)
                let! decision = authenticate config isApi ctx
                Expect.equal decision expected header
            }
            let access = "Cf-Access-Jwt-Assertion"
            let expiry = DateTime.UtcNow.AddMinutes(5.)
            let valid = issue config.Issuer "admin" expiry
            do! check false access valid (Granted Admin)
            do! check true access valid Unauthenticated
            do! check false access (issue config.Issuer "api" expiry) Unauthenticated
            do! check false access (issue "https://other.invalid" "admin" expiry) Unauthenticated
            do! check false access (issue config.Issuer "admin" (DateTime.UtcNow.AddMinutes(-5.))) Unauthenticated
            do! check false access (valid.Substring(0, valid.LastIndexOf('.') + 1) + "invalid") Unauthenticated
            do! check false "Authorization" ("Bearer " + valid) Unauthenticated
        }
        test "an email or subject alone is insufficient" {
            for claims in [ ["email", "andrew@meiermade.com"]; ["sub", "access-user"]; [] ] do
                let user = principal claims
                Expect.equal (authorizeUser true user) Denied "API"
                Expect.equal (authorizeUser false user) Denied "Admin"
        }
    ]
