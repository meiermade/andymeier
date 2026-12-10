module App.Articles.Posts.IntroducingFSharpViewEngine

open App.Articles
open App.Articles.Shared
open FSharp.ViewEngine
open System
open type Html

let private metadata: ArticleMetadata =
    { permalink = "introducing-fsharp-viewengine"
      title = "Introducing FSharp.ViewEngine: Why I Write HTML in F#"
      summary = "Why I built a view engine for my Giraffe apps, how the syntax changed, and why I now ship components as editable source."
      cover = "https://assets.meiermade.com/andymeier/articles/shared/gradient-purple-4776537cdf89.webp"
      tags = [| "F#"; "Programming" |]
      createdAt = DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero)
      updatedAt = None }

let private link href (label: string) = a { _href href; text label }
let private paragraph (value: string) = p { text value }

let private example language (source: string) = pre {
    code {
        _class $"language-{language}"
        text source
    }
}

let private introduction =
    [ p {
          strong { "TL;DR:" }
          " "
          link "https://fve.meiermade.com/" "FSharp.ViewEngine"
          " is a small library for building and rendering HTML views in F#."
      } ]

let private overview =
    [ p {
          "I love building web apps in F#. One of the ideas that got me into it came from Scott Wlaschin’s "
          em { "Domain Modeling Made Functional" }
          ": think of a web request as a function from a request to a response, built by composing smaller functions. In "
          link "https://github.com/swlaschin/DomainModelingMadeFunctional/blob/master/src/OrderTaking/PlaceOrder.Api.fs#L19" "the book’s order-taking example"
          ", that’s "
          code { "HttpRequest -> Async<HttpResponse>" }
          ". Giraffe brings that style to ASP.NET Core with composable HTTP handlers."
      }
      paragraph
          "With htmx or Datastar, that same server can return a whole page or just the HTML that changed. If someone filters a table, I can return the new rows from the server instead of maintaining a separate API, client-side state, and a React view just to display them. The app can still feel interactive. I just have fewer pieces to keep in sync."
      p {
          "I wanted the views to compose as nicely as the handlers. That’s why I built FSharp.ViewEngine. I now use it in production across many of the web apps I build for clients. "
          link "https://github.com/meiermade/andymeier" "This blog"
          "—including the article you’re reading—is built with it too."
      } ]

let private sections =
    [ ArticlePage.section "overview" "Overview" overview
      ArticlePage.section
          "lists-to-blocks"
          "From lists to computation expressions"
          [ p {
                "I started the project in May 2023. I liked the function-based style of "
                link "https://github.com/dbrattli/Feliz.ViewEngine" "Feliz.ViewEngine"
                ", and I borrowed the underscore convention for attributes from "
                link "https://github.com/giraffe-fsharp/Giraffe.ViewEngine" "Giraffe.ViewEngine"
                ". The "
                link "https://github.com/meiermade/FSharp.ViewEngine/blob/12f504f/README.md" "first README"
                " shows what the syntax looked like: a tag took a list, and I put nested markup inside an explicit "
                code { "_children" }
                ". A small list of recent posts looked like this in that style:"
            }
            example "fsharp" """open FSharp.ViewEngine
open type Html

let postItem (title: string) =
    li [ _children title ]

let recentPosts (titles: string list) =
    let content =
        if List.isEmpty titles then
            p [ _children "No posts yet." ]
        else
            ul [ _children (List.map postItem titles) ]

    div [
        _id "recent-posts"
        _children [
            h2 [ _children "Recent posts" ]
            content
        ]
    ]"""
            p {
                "I liked how "
                link "https://github.com/Lanayx/Oxpecker" "Oxpecker.ViewEngine"
                " and "
                link "https://github.com/fsbolero/Bolero" "Bolero"
                " used computation expressions. Their blocks read closer to HTML, so I took FSharp.ViewEngine in that direction. By February 2026, the builder let me write the same view like this:"
            }
            example "fsharp" """open FSharp.ViewEngine
open type Html

let postItem (title: string) =
    li { title }

let recentPosts (titles: string list) =
    div {
        _id "recent-posts"
        h2 { "Recent posts" }

        if List.isEmpty titles then
            p { "No posts yet." }
        else
            ul {
                for title in titles do
                    postItem title
            }
    }

let html = recentPosts [ "First post"; "Second post" ] |> Render.toString"""
            p {
                "Both versions are F#. What changed is where I can put the code: the empty-state branch now sits exactly where it renders, and the loop sits inside the list it fills. Implicit yields let me put attributes, strings, and child elements in the same block without writing "
                code { "yield" }
                " or wrapping them in "
                code { "_children" }
                ". The underscore still tells me at a glance that "
                code { "_id" }
                " is an attribute, not a child. And "
                code { "postItem" }
                " is just a function. I can call it from this view or any other view that needs the same markup."
            } ]
      ArticlePage.section
          "datastar-and-rocket"
          "Adding interaction with Datastar"
          [ p {
                "My early apps used htmx for requests that updated the page and Alpine.js for things I could handle in the browser, like showing or hiding part of a view. The first README has both in one example. I moved toward "
                link "https://data-star.dev/" "Datastar"
                " because one library could handle both, and I could still keep the server in charge of what it rendered. I write the markup in F# and put the behavior on the elements it belongs to. The "
                link "https://fve.meiermade.com/extensions/datastar" "Datastar helpers"
                " use the same underscore convention as the HTML attributes."
            }
            p {
                "For more involved interactions, I like Datastar’s Rocket library. A dropdown, for example, needs behavior for opening, closing, and moving focus. I don’t want each page to wire that up again. Rocket lets me keep the behavior with the web component; the F# view can use the component without spelling out those details. Neither Datastar nor Rocket is needed to render the recent-posts view above."
            } ]
      ArticlePage.section
          "components-as-source"
          "Why I stopped shipping components as a DLL"
          [ p {
                "As I built more apps, I kept reaching for the same buttons, menus, and layouts. Copying them was easy the first time. Keeping their appearance and behavior consistent after I fixed something was harder. In August 2026 I put the shared pieces in a "
                link "https://github.com/meiermade/FSharp.ViewEngine/commit/3535d89" "compiled Components package"
                "."
            }
            paragraph
                "The package worked, but it put the code I wanted to change behind a DLL. We shipped a source manifest for Tailwind because it needs to see the class names when it builds the app’s CSS. That was another thing for each app to wire up. I wanted the source Tailwind scanned to be the same source I could open and edit."
            p {
                "I liked the way "
                link "https://ui.shadcn.com/" "shadcn/ui"
                " handles this: give me a working component, then let me own the code. In September I switched to that model with the "
                link "https://github.com/meiermade/FSharp.ViewEngine/commit/ee28d8e" "fve CLI"
                ". It installs the components I choose, along with their dependencies, as F# and JavaScript source in the project. Tailwind can scan the installed files alongside the rest of the app. I can keep the defaults or change the markup, styling, or behavior where I use it. The tradeoff is that updates to edited files aren’t automatic; I can inspect the differences and decide what to take."
            } ]
      ArticlePage.section
          "presentations"
          "The same idea works for presentations"
          [ paragraph
                "I build a lot of client presentations, and I’ve found it easier to have an agent edit a deck as source code than ask it to manipulate PowerPoint or Google Slides. I can define a slide layout once as an F# function, then reuse it across the deck. The agent can change the content or add a slide without rebuilding the layout each time, and I can change the layout in one place."
            p {
                "A chart or a Mermaid diagram can live alongside the text, and I can open the result in a browser. The "
                link "https://fve.meiermade.com/guides/presentations" "presentation guide"
                " shows how to put a deck together, and the "
                link "https://fve.meiermade.com/examples/presentation" "Geldos example deck"
                " shows what that looks like."
            } ]
      ArticlePage.section
          "getting-started"
          "Where to start"
          [ p {
                "If all you want is to write HTML in F#, install the "
                link "https://www.nuget.org/packages/FSharp.ViewEngine" "FSharp.ViewEngine NuGet package"
                " and try the "
                link "https://fve.meiermade.com/getting-started/first-view" "first-view guide"
                ". You don’t need the CLI, Tailwind, or a JavaScript framework for that."
            }
            example "bash" "dotnet add package FSharp.ViewEngine"
            p {
                "If you want the reusable controls, browse the "
                link "https://fve.meiermade.com/components" "component catalog"
                " and use the "
                link "https://fve.meiermade.com/components/installation" "CLI installation guide"
                " to bring the ones you need into your project. The DSL is what made me want to write views this way. Editable components are how I keep using it across apps without making every app look or work exactly the same."
            }
            p {
                "I wrote this for the "
                link "https://sergeytihon.com/2026/10/25/f-advent-calendar-in-english-2026/" "2026 F# Advent Calendar"
                ". Thanks to Sergey Tihon for organizing it."
            } ] ]

let article = Article.create metadata (ArticlePage.primary metadata introduction sections)
