module Views

open Giraffe.ViewEngine
open System
open Types
open HtmlIndent

let private isPostsPath (path: string) =
    path = "/posts" || path.StartsWith "/post/"

let private navLink (isCurrent: bool) (href: string) (label: string) =
    let current = if isCurrent then " aria-current=\"page\"" else ""
    $"""<a href="{href}"{current}>{label}</a>"""

let private siteDescription pageTitle =
    if pageTitle <> personalWebsiteLabel then
        $"{personalWebsiteLabel}: {pageTitle}"
    else
        pageTitle

/// The page shell, written the way its output should look. `content` is block-per-line HTML
/// and is re-indented to sit inside <main>.
let private layout (path: string) (pageTitle: string) (content: string) =
    let title = escape pageTitle
    let description = escape (siteDescription pageTitle)

    let nav =
        [ navLink (isPostsPath path) "/posts" "Posts"
          navLink (path = "/resume") "/resume" "Resume"
          navLink (path = "/uses") "/uses" "Uses"
          navLink false "/rss" "RSS" ]
        |> List.map (fun link -> "          " + link)
        |> String.concat "\n"

    $"""<!DOCTYPE html>
<html lang="en">
  <head>
    <meta charset="UTF-8">
    <link rel="stylesheet" href="/css/normalise.css">
    <link rel="stylesheet" href="/css/index-be57e8fa.css">
    <meta name="viewport" content="width=device-width, initial-scale=1.0">
    <link rel="icon" type="image/svg+xml" href="/images/icon.svg">
    <title>{title}</title>
    <meta name="description" content="{description}">
    <meta property="og:title" content="{title}">
    <meta property="og:description" content="{description}">
    <meta property="og:image" content="{siteUrl}/images/metaV1.png">
    <meta property="og:url" content="{escape (siteUrl + path)}">
    <meta property="og:type" content="website">
    <meta name="author" content="Iain Schmitt">
  </head>
  <body>
    <div class="page">
      <header class="sidebar">
        <a href="/" class="brand">Iain Schmitt</a>
        <nav>
{nav}
        </nav>
      </header>
      <main class="md-content">
{indentHtml 4 content}
      </main>
    </div>
  </body>
</html>
"""

let postListHtml (maybeLimit: int option) (pairs: PostYamlHeaderPair array) : string =
    let visiblePairs =
        match maybeLimit with
        | Some limit -> Array.truncate limit pairs
        | None -> pairs

    let items =
        visiblePairs
        |> Array.map (fun pair ->
            // Titles may contain inline markup (e.g. <i>), so they are emitted as-is.
            $"""<li>{escape pair.Header.Date}: <a href="/post/{escape (markdownFileName pair.Path)}">{escapeAmpersands pair.Header.Title}</a></li>""")
        |> String.concat "\n"

    let more =
        match maybeLimit with
        | Some _ -> "\n<nav class=\"post-list-more\">\n<a href=\"/posts\">All Posts →</a>\n</nav>"
        | None -> ""

    $"<ul>\n{items}\n</ul>{more}"

let directMarkdownView (path: string) (title: string) (body: string) (extraHtml: string) =
    layout path title (body + "\n" + extraHtml)

let errorView (title: string) (body: string) (errorCode: int) =
    layout
        ""
        title
        $"""<div class="center">
<h1>Error {errorCode}</h1>
<p>{escape body}</p>
<a href="/">Back to home</a>
</div>"""

let rssItem (pair: PostYamlHeaderPair) (content: string) (baseUrl: string) =
    let safeContent = content.Replace("]]>", "]]]]><![CDATA[>")

    tag
        "item"
        []
        [ tag "title" [] [ encodedText (withoutTags pair.Header.Title) ]
          tag "link" [] [ encodedText $"{baseUrl}/post/{markdownFileName pair.Path}" ]
          tag "pubDate" [] [ encodedText (DateTime.Parse(pair.Header.Date).ToString("R")) ]
          tag "description" [] [ rawText $"<![CDATA[{safeContent}]]>" ] ]

let rssChannelView (title: string) (link: string) (description: string) (items: XmlNode list) =
    tag
        "rss"
        [ attr "version" "2.0" ]
        [ tag
              "channel"
              []
              [ tag "title" [] [ encodedText title ]
                tag "link" [] [ encodedText link ]
                tag "description" [] [ encodedText description ]
                yield! items ] ]
