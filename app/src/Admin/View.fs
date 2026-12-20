module AndyMeier.Admin.View

open System
open System.Globalization
open AndyMeier.Domain.PeptideLog
open FSharp.ViewEngine
open type Html

let private culture = CultureInfo.InvariantCulture
let private number (n: decimal) = n.ToString(culture)
let path id = $"/peptide-log/{id}"
let private csrf token = input { _type "hidden"; _name "__RequestVerificationToken"; _value token }

let page token heading (content: HtmlElement) =
    html {
        _lang "en"
        head {
            meta { _charset "utf-8" }
            meta { _name "viewport"; _content "width=device-width, initial-scale=1" }
            title { text heading; " · Personal data" }
            link { _rel "stylesheet"; _href "/admin.css" }
        }
        body {
            header {
                a { _href "/peptide-log"; "Personal data / Peptide log" }
                form {
                    _action "/sign-out"; _method "post"; csrf token
                    button { _type "submit"; _class "secondary"; "Sign out" }
                }
            }
            main { content }
        }
    } |> Render.toHtmlDocString

let index (entries: Entry list) =
    div {
        section {
            h1 { "Peptide log" }
            a { _class "button"; _href "/peptide-log/new"; "New entry" }
        }
        if entries.IsEmpty then p { "No entries yet." }
        else
            div {
                _class "scroll"
                table {
                    thead { tr { for label in ["Date"; "Time"; "Peptide"; "Dose"; "Observations"] do th { _scope "col"; text label } } }
                    tbody {
                        for entry in entries do
                            tr {
                                th { _scope "row"; a { _href (path entry.Id); text (entry.Date.ToString("MMM d, yyyy", culture)) } }
                                td {
                                    if entry.Approximate then "Around "
                                    text (entry.Time.ToString("h:mm tt", culture))
                                }
                                td { text entry.Peptide }
                                td { text $"{number entry.Units} units · {number entry.Micrograms} mcg" }
                                td { text entry.Observations }
                            }
                    }
                }
            }
    }

let editor token (id: Guid option) (get: string -> string) error =
    let field labelText name kind = label {
        text labelText
        input {
            _name name; _type kind; _value (get name); _required true
            if kind = "number" then _attr ("step", "any")
            if name = "peptide" then _attr ("maxlength", "100")
        }
    }
    div {
        _class "editor"
        h1 { if id.IsSome then "Edit entry" else "New entry" }
        match error with
        | Some message -> p { _role "alert"; text message }
        | None -> ()
        form {
            _method "post"; _action (id |> Option.map path |> Option.defaultValue "/peptide-log")
            csrf token
            field "Peptide" "peptide" "text"
            div { _class "pair"; field "Date" "date" "date"; field "Time" "time" "time" }
            label {
                _class "check"
                input { _name "approximate"; _type "checkbox"; _value "yes"; _checked (get "approximate" = "yes") }
                "Approximate time"
            }
            div { _class "pair"; field "Units" "units" "number"; field "Micrograms" "micrograms" "number" }
            label { "Observations"; textarea { _name "observations"; _attr ("maxlength", "4000"); text (get "observations") } }
            section {
                button { _type "submit"; "Save entry" }
                a { _href "/peptide-log"; "Cancel" }
            }
        }
        match id with
        | Some key ->
            details {
                summary { "Delete entry" }
                form {
                    _method "post"; _action (path key + "/delete"); csrf token
                    p { "Delete this entry permanently?" }
                    button { _class "danger"; _type "submit"; "Confirm delete" }
                }
            }
        | None -> ()
    }

let values (entry: Entry) = function
    | "peptide" -> entry.Peptide
    | "date" -> entry.Date.ToString("yyyy-MM-dd", culture)
    | "time" -> entry.Time.ToString("HH:mm", culture)
    | "approximate" when entry.Approximate -> "yes"
    | "units" -> number entry.Units
    | "micrograms" -> number entry.Micrograms
    | "observations" -> entry.Observations
    | _ -> ""
