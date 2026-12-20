module AndyMeier.Admin.Handler

open System
open System.Globalization
open System.Text.Json
open Microsoft.AspNetCore.Antiforgery
open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authentication.JwtBearer
open Microsoft.AspNetCore.Authentication.OpenIdConnect
open Microsoft.AspNetCore.Http
open Giraffe
open AndyMeier.Application.PeptideLog

let private fail = function
    | Forbidden -> setStatusCode 403 >=> text "Forbidden"
    | NotFound -> setStatusCode 404 >=> text "Entry not found"
    | Invalid message -> setStatusCode 400 >=> text message

let private readDetails (ctx: HttpContext) = task {
    if not (ctx.Request.HasJsonContentType()) then return Error (Invalid "Expected a JSON body.")
    else
        try
            let! input = ctx.Request.ReadFromJsonAsync<Details>(ctx.RequestAborted)
            return Ok input
        with :? JsonException -> return Error (Invalid "Invalid entry JSON.")
}

let private api (service: Service) role : HttpHandler =
    let list : HttpHandler = fun next ctx -> task {
        let! result = service.List { Role = role } ctx.RequestAborted
        return! ctx.WriteJsonAsync(result.Entries)
    }
    let get id : HttpHandler = fun next ctx -> task {
        match! service.Get { Role = role; Id = id } ctx.RequestAborted with
        | Ok result -> return! ctx.WriteJsonAsync(result.Entry)
        | Error e -> return! fail e next ctx
    }
    let save id : HttpHandler = fun next ctx -> task {
        match! readDetails ctx with
        | Error e -> return! fail e next ctx
        | Ok details ->
            match id with
            | None ->
                match! service.Create { Role = role; Details = details } ctx.RequestAborted with
                | Error e -> return! fail e next ctx
                | Ok result ->
                    ctx.Response.StatusCode <- 201
                    ctx.Response.Headers.Location <- View.path result.Created.Id
                    return! ctx.WriteJsonAsync(result.Created)
            | Some key ->
                match! service.Update { Role = role; Id = key; Details = details } ctx.RequestAborted with
                | Error e -> return! fail e next ctx
                | Ok result -> return! ctx.WriteJsonAsync(result.Updated)
    }
    let remove id : HttpHandler = fun next ctx -> task {
        match! service.Delete { Role = role; Id = id } ctx.RequestAborted with
        | Error e -> return! fail e next ctx
        | Ok _ -> return! setStatusCode 204 next ctx
    }
    choose [
        GET >=> choose [ route "/peptide-log" >=> list; routef "/peptide-log/%O" get ]
        if role = Reader then fail Forbidden
        POST >=> route "/peptide-log" >=> save None
        PUT >=> routef "/peptide-log/%O" (Some >> save)
        DELETE >=> routef "/peptide-log/%O" remove
    ]

let private formDetails (get: string -> string) : Details =
    let culture = CultureInfo.InvariantCulture
    let number name = Decimal.TryParse(get name, NumberStyles.AllowDecimalPoint, culture) |> snd
    let valid, time = TimeOnly.TryParseExact(get "time", "HH:mm", culture, DateTimeStyles.None)
    { Peptide = get "peptide"
      Date = DateOnly.TryParseExact(get "date", "yyyy-MM-dd", culture, DateTimeStyles.None) |> snd
      Time = if valid then Nullable time else Nullable()
      Approximate = Nullable (get "approximate" = "yes")
      Units = number "units"
      Micrograms = number "micrograms"
      Observations = get "observations" }

let private ui (service: Service) : HttpHandler =
    let render heading content : HttpHandler = fun next ctx ->
        let token = ctx.GetService<IAntiforgery>().GetAndStoreTokens(ctx).RequestToken
        htmlString (View.page token heading (content token)) next ctx
    let editor id values error = render "Peptide log" (fun token -> View.editor token id values error)
    let index : HttpHandler = fun next ctx -> task {
        let! result = service.List { Role = Admin } ctx.RequestAborted
        return! render "Peptide log" (fun _ -> View.index result.Entries) next ctx
    }
    let edit id : HttpHandler = fun next ctx -> task {
        match! service.Get { Role = Admin; Id = id } ctx.RequestAborted with
        | Error e -> return! fail e next ctx
        | Ok result -> return! editor (Some id) (View.values result.Entry) None next ctx
    }
    let back = redirectTo false "/peptide-log"
    let save id : HttpHandler = fun next ctx -> task {
        let! form = ctx.Request.ReadFormAsync(ctx.RequestAborted)
        let value (name: string) = form[name].ToString()
        let details = formDetails value
        let! result = task {
            match id with
            | Some key ->
                let! updated = service.Update { Role = Admin; Id = key; Details = details } ctx.RequestAborted
                return updated |> Result.map ignore
            | None ->
                let! created = service.Create { Role = Admin; Details = details } ctx.RequestAborted
                return created |> Result.map ignore
        }
        match result with
        | Ok () -> return! back next ctx
        | Error (Invalid message) -> return! (setStatusCode 400 >=> editor id value (Some message)) next ctx
        | Error e -> return! fail e next ctx
    }
    let remove id : HttpHandler = fun next ctx -> task {
        match! service.Delete { Role = Admin; Id = id } ctx.RequestAborted with
        | Error e -> return! fail e next ctx
        | Ok _ -> return! back next ctx
    }
    let logout : HttpHandler = fun next ctx -> task {
        do! ctx.SignOutAsync()
        return! text "Signed out." next ctx
    }
    let csrf : HttpHandler = fun next ctx -> task {
        let! valid = ctx.GetService<IAntiforgery>().IsRequestValidAsync(ctx)
        if valid then return! next ctx else return! fail Forbidden next ctx
    }
    choose [
        GET >=> choose [
            route "/" >=> back
            route "/peptide-log" >=> index
            route "/peptide-log/new" >=> editor None (fun _ -> "") None
            routef "/peptide-log/%O" edit
        ]
        POST >=> csrf >=> choose [
            route "/sign-out" >=> logout
            route "/peptide-log" >=> save None
            routef "/peptide-log/%O" (Some >> save)
            routef "/peptide-log/%O/delete" remove
        ]
    ]

let routes (config: Access.Config) service : HttpHandler = fun next ctx -> task {
    if ctx.Request.Host.Value = config.ApiHost then
        let! auth = ctx.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme)
        if not auth.Succeeded then return! (setStatusCode 401 >=> text "Unauthorized") next ctx
        else
            match Access.apiRole config auth.Principal with
            | Some role -> return! api service role next ctx
            | None -> return! fail Forbidden next ctx
    elif ctx.Request.Host.Value <> config.AdminHost then return! fail NotFound next ctx
    elif ctx.User.Identity.IsAuthenticated && Access.isOwner ctx.User then return! ui service next ctx
    else
        do! ctx.ChallengeAsync(OpenIdConnectDefaults.AuthenticationScheme)
        return Some ctx
}
