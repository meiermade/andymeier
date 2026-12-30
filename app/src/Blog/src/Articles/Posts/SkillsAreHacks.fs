module App.Articles.Posts.SkillsAreHacks

open App.Articles
open App.Articles.Shared
open FSharp.ViewEngine
open System
open type Html

let private metadata: ArticleMetadata =
    { permalink = "skills-are-hacks"
      title = "Skills Are Hacks"
      summary = "Why I’m writing evals for skills I hope to delete."
      cover = "https://assets.meiermade.com/andymeier/articles/shared/gradient-purple-4776537cdf89.webp"
      tags = [| "AI"; "Programming" |]
      createdAt = DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero)
      updatedAt = None }

let private link href (label: string) = a { _href href; text label }

let private introduction =
    [ p { "I say this as someone who spends a considerable amount of time writing and maintaining them." }
      p {
          "If you haven’t used "
          link "https://agentskills.io/" "Agent Skills"
          " before, a skill is a directory with a "
          code { "SKILL.md" }
          " file that tells the agent when and how to do something. It can also contain scripts, reference documentation, templates and other resources the agent can use as needed."
      }
      p { "A skill lets me change the behavior of a model without changing the model itself." }
      p {
          "In his talk "
          link "https://www.youtube.com/watch?v=0vphxNt4wyk&t=187s" "Don’t Ship Skills Without Evals"
          ", Philipp Schmid from Google DeepMind distinguishes between capability skills and preference skills. The first teach a model to do something it can’t reliably do yet. The second teach it how you like things done."
      }
      iframe {
          _class "my-6 aspect-video w-full rounded-lg border-0"
          _src "https://www.youtube-nocookie.com/embed/0vphxNt4wyk"
          _title "Don’t Ship Skills Without Evals — Philipp Schmid, Google DeepMind"
          _loading "lazy"
          _allowfullscreen true
      }
      p { "I started looking through my own skills to see which category each one fell into. Quite a few were a mix of both. I also realized I was writing a lot of skills to work around limitations in software other people had built. So I ended up with three reasons I write skills." } ]

let private sections =
    [ ArticlePage.section "model-capabilities" "Things the model should already know how to do"
          [ p {
                "I have a skill called "
                code { "reviewing-pull-request" }
                " that tells my agents what to look for when reviewing code, how to investigate potential bugs and how to communicate their findings."
            }
            p { "Some of those instructions are personal preferences. I like each finding to appear as an inline comment on the line of code that caused the problem. I also want all the comments submitted together as a single review." }
            p { "Other instructions are there because the models weren’t particularly good at reviewing code when I wrote the skill. I shouldn’t have to tell a model how to find bugs." }
            p {
                "One idea I took away from Philipp’s talk was to "
                link "https://www.youtube.com/watch?v=0vphxNt4wyk&t=1206s" "use evals to figure out when to retire a skill"
                ". So I started writing tests for mine."
            }
            p { "In one test, I give the agent a pull request that changes how records are grouped into batches. There are two bugs. The code drops the last few records, and it mishandles the case where the first record is too big to fit in a batch. I want the agent to find both. In another test, I give it a perfectly good change and see if it can approve it without inventing a problem." }
            p {
                "I run these evals using "
                link "https://pi.dev/" "Pi"
                ", the coding agent I use for my day-to-day work. I can run the same tests with the skill, with a shorter version of it and without it altogether."
            }
            p { "When a new model comes out, I can run the tests again. If it consistently catches the same bugs without my instructions, I can delete those instructions and keep the tests." }
            p {
                "I remember reading the first of the "
                link "https://devblogs.microsoft.com/semantic-kernel/early-lessons-from-gpt-4-the-schillace-laws/" "Schillace Laws of Semantic AI"
                " in Microsoft’s Semantic Kernel documentation a few years ago. It’s stuck with me ever since."
            }
            blockquote { p { "Don’t write code if the model can do it; the model will get better, but the code won’t." } }
            p { "I think the same principle applies to skills. Eventually, the only instructions left in my pull request review skill should be my personal preferences." } ]
      ArticlePage.section "software-integrations" "Things the software should make easier to do"
          [ p {
                "I use "
                link "https://www.metabase.com/" "Metabase"
                " for business intelligence. I’d like to be able to ask my agent a question about my data and have it figure out how to answer it."
            }
            p { "Metabase has a REST API and even an API specifically designed for agents. So why do I need a skill?" }
            p { "For one, I don’t need my agent to read the documentation for every endpoint Metabase exposes just to answer a question about sales. I also run Metabase behind Cloudflare Access, so the agent has to authenticate with two different services to run a single query." }
            p {
                "To work around this, I wrote a command-line tool that wraps the Metabase API. My "
                code { "querying-metabase" }
                " skill bundles that tool with instructions for just the operations I want the agent to use, like finding tables, inspecting their schemas and running queries."
            }
            p { "The agent tells the tool which Metabase instance to query. The tool looks up the credentials for that instance and adds both the Cloudflare Access credentials and the Metabase API key to the request. I only had to figure out how to do that once." }
            p {
                "What’s frustrating is that "
                link "https://developers.cloudflare.com/cloudflare-one/access-controls/applications/http-apps/authorization-cookie/validating-json/" "Cloudflare Access already sends a signed JSON Web Token (JWT)"
                " to the application identifying who made the request. The "
                link "https://www.metabase.com/docs/latest/ai/agent-api" "Metabase Agent API supports JWTs"
                " on its Pro and Enterprise plans. But Metabase expects a token signed with a shared secret, so I can’t just pass it the token Cloudflare issued."
            }
            p {
                "I’d like to tell Metabase to trust my Cloudflare Access issuer, verify the token using Cloudflare’s public keys and check that it was issued for this application. Metabase could then look up the agent by email and apply its usual permissions. I wouldn’t need a separate Metabase API key."
            }
            p { "I’d much rather just tell my agent where my Metabase instance is hosted." }
            p {
                "From there it should be able to discover the API, read the documentation, authenticate using its own identity and query the data I’ve given it access to. We already have a lot of the pieces with standards like "
                link "https://www.openapis.org/" "OpenAPI"
                " and "
                link "https://oauth.net/2/" "OAuth"
                ". If more services put those pieces together, I could get rid of a lot of custom command-line tools and the skills that explain how to use them."
            } ]
      ArticlePage.section "personal-preferences" "Things I prefer to do a certain way"
          [ p {
                "Here are two instructions from my "
                code { "ui-design" }
                " skill:"
            }
            blockquote {
                p { "Default collection pages to infinite scrolling." }
                p { "On detail pages, default each related-record table section to at most ten items per page, with pagination in that section’s footer." }
            }
            p { "In other words, if I’m looking through a list of customers, I want to keep scrolling. If I’m looking at a single customer, I want to see ten orders at a time so I can get to the rest of the information on the page." }
            p { "Why would a frontier model know that about me? Another developer might prefer the exact opposite." }
            p { "I don’t mind having skills that describe my preferences. The problem is maintaining them." }
            p { "I’ll often be working on several web apps at once. I’ll correct an agent on something it’s doing in one app, switch to another terminal and find myself making the exact same correction five minutes later. I haven’t updated the skill yet." }
            p { "If I were working with another developer, I wouldn’t expect to have to explain the same preference every time we switched projects. I’d expect them to remember." }
            p { "I expect the same from my agents." }
            p { "I’ve been thinking a lot lately about agent memory. I’m starting to wonder whether the instructions in my preference skills are really just manually maintained memories." }
            p { "If I tell one agent that I prefer infinite scrolling on collection pages, I’d like the agent in the other terminal to know that before it builds the next one. Over time, my agents should learn how I like to do things simply by working with me." }
            p { "I shouldn’t have to maintain a Git repository documenting my personality." } ]
      ArticlePage.section "fewer-skills" "Why I expect to write fewer skills"
          [ p { "I think three things will shrink my collection of skills over time:" }
            ul {
                li { "Models will get better." }
                li { "Software will get easier for agents to use." }
                li { "Agents will get better at remembering." }
            }
            p { "In the meantime, I’ll keep writing skills. And I’ll keep writing evals so I know when I can delete them." } ] ]

let article = Article.create metadata (ArticlePage.primary metadata introduction sections)
