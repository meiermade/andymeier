module AdminTests

open System
open System.Security.Claims
open Expecto
open AndyMeier.Admin.Access
open AndyMeier.Application.PeptideLog

let private config =
    { ClientId = "test-client"
      ClientSecret = "unused"
      AdminHost = "admin.example.test"
      ApiHost = "api.example.test"
      ReaderSubject = "10001" }

let private principal (claims: (string * string) list) =
    claims |> List.map (fun (key, value) -> Claim(key, value))
    |> fun values -> ClaimsPrincipal(ClaimsIdentity(values, "test"))

let private owner =
    [ "sub", "123"; "aud", config.ClientId; "hd", "meiermade.com"
      "email", "andrew@meiermade.com"; "email_verified", "true" ]

[<Tests>]
let tests =
    testList "personal data" [
        test "only verified owner claims from the expected Workspace are accepted" {
            Expect.isTrue (isOwner (principal owner)) "interactive owner"
            Expect.equal (apiRole config (principal owner)) (Some Admin) "API owner"
            for key, value in [ "email_verified", "false"; "email", "someone@meiermade.com"; "hd", "other.test"; "sub", "" ] do
                let other = owner |> List.map (fun (k,v) -> k, if k = key then value else v) |> principal
                Expect.isFalse (isOwner other) key
                Expect.isNone (apiRole config other) key
        }
        test "the service account is a reader only for the API audience" {
            let api = "https://api.example.test"
            let reader = principal [ "sub", config.ReaderSubject; "aud", api ]
            Expect.equal (apiRole config reader) (Some Reader) "Blog reader"
            Expect.isFalse (isOwner reader) "not a user"
            for sub, aud in [ config.ReaderSubject, config.ClientId; "other", api; config.ReaderSubject, "https://other.test" ] do
                Expect.isNone (apiRole config (principal [ "sub", sub; "aud", aud ])) "not the Blog/API pair"
            Expect.isNone (apiRole config (principal (("aud", api)::owner))) "ambiguous audience"
        }
    ]
