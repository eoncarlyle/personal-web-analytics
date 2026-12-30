module MarkdownHandlers

open System
open System.IO
open Giraffe
open Markdig

open Types
open Yaml
open Views
open HtmlFormatter

type private IncludedPostLinks =
    | NoPostLinks
    | AllPostLinks
    | LimitedPostLinks of int

let private markdownFileHandler
    (isStatic: bool)
    (postMarkdownRoot: string)
    (markdownPath: MarkdownPath)
    (routePath: string)
    (metaPageTitle: string)
    (includedPostLinks: IncludedPostLinks)
    : HttpHandler =

    let pageTitle = withoutTags metaPageTitle

    let renderPage () =
        let htmlBody =
            MarkdownPath.toString markdownPath
            |> File.ReadAllText
            |> fun markdownContents -> Markdown.ToHtml(markdownContents, markdownPipeline)

        let extraNodes =
            match includedPostLinks with
            | NoPostLinks -> []
            | LimitedPostLinks count ->
                postsNewestFirst postMarkdownRoot |> postListNodes (Some count)
            | AllPostLinks ->
                postsNewestFirst postMarkdownRoot |> postListNodes None

        directMarkdownView routePath pageTitle htmlBody extraNodes
        |> prettyDocument

    if isStatic then
        let html = renderPage ()
        publicResponseCaching 60 None >=> htmlString html
    else
        noResponseCaching >=> warbler (fun _ -> htmlString (renderPage ()))

let getPostMarkdownRoot baseDirectory =
    Path.Combine(baseDirectory, "posts", "source")

let markdownRoutes isStatic (baseDirectory: String) : HttpHandler list =
    let postMarkdownRoot = getPostMarkdownRoot baseDirectory

    let markdownPaths =
        [| postMarkdownRoot; Path.Combine(baseDirectory, "WebRoot", "markdown") |]
        |> Array.map getMarkdownPaths
        |> Array.concat

    let markdownRouteHandler markdownPath : HttpHandler =
        let routeAndRender routePath title includedLinks =
            route routePath
            >=> markdownFileHandler isStatic postMarkdownRoot markdownPath routePath title includedLinks

        match MarkdownPath.toString markdownPath |> Path.GetFileName with
        | "landing.md" -> routeAndRender "/" personalWebsiteLabel (LimitedPostLinks 7)
        | "posts.md" -> routeAndRender "/posts" "Iain Schmitt's Blog Posts" AllPostLinks
        | "uses.md" -> routeAndRender "/uses" "Iain Schmitt's Uses Page" NoPostLinks
        | "resume.md" -> routeAndRender "/resume" "Iain Schmitt's Resume" NoPostLinks
        | _ ->
            let postTitle =
                maybeYamlHeader markdownPath
                |> Option.map _.Title
                |> Option.defaultValue personalWebsiteLabel

            routeAndRender $"/post/{markdownFileName markdownPath}" postTitle NoPostLinks

    markdownPaths
    |> Array.map markdownRouteHandler
    |> Array.toList
