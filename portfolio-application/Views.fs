module Views

open Giraffe.ViewEngine
open System
open Types

let private isPostsPath (path: string) =
    path = "/posts" || path.StartsWith "/post/"

let private navLink (isCurrent: bool) (href: string) (label: string) =
    let attrs =
        if isCurrent then
            [ _href href; attr "aria-current" "page" ]
        else
            [ _href href ]

    a attrs [ encodedText label ]

let private siteDescription pageTitle =
    if pageTitle <> personalWebsiteLabel then
        $"{personalWebsiteLabel}: {pageTitle}"
    else
        pageTitle

let private layout (path: string) (pageTitle: string) (content: XmlNode list) =
    html
        [ _lang "en" ]
        [ head
              []
              [ meta [ _charset "UTF-8" ]
                link [ _rel "stylesheet"; _href "/css/normalise.css" ]
                link [ _rel "stylesheet"; _href "/css/index-be57e8fa.css" ]
                meta [ _name "viewport"; _content "width=device-width, initial-scale=1.0" ]
                link [ _rel "icon"; _type "image/svg+xml"; _href "/images/icon.svg" ]
                title [] [ encodedText pageTitle ]
                meta [ _name "description"; _content <| siteDescription pageTitle ]
                meta [ attr "property" "og:title"; _content pageTitle ]
                meta [ attr "property" "og:description"; _content <| siteDescription pageTitle ]
                meta [ attr "property" "og:image"; _content $"{siteUrl}/images/metaV1.png" ]
                meta [ attr "property" "og:url"; _content $"{siteUrl}{path}" ]
                meta [ attr "property" "og:type"; _content "website" ]
                meta [ _name "author"; _content "Iain Schmitt" ] ]
          body
              []
              [ div
                    [ _class "page" ]
                    [ header
                          [ _class "sidebar" ]
                          [ a [ _href "/"; _class "brand" ] [ encodedText "Iain Schmitt" ]
                            nav
                                []
                                [ navLink (isPostsPath path) "/posts" "Posts"
                                  navLink (path = "/resume") "/resume" "Resume"
                                  navLink (path = "/uses") "/uses" "Uses"
                                  navLink false "/rss" "RSS" ] ]
                      main [ _class "md-content" ] content ] ] ]

let postListNodes (maybeLimit: int option) (pairs: PostYamlHeaderPair array) : XmlNode list =
    let visiblePairs =
        match maybeLimit with
        | Some limit -> Array.truncate limit pairs
        | None -> pairs

    let items =
        visiblePairs
        |> Array.map (fun pair ->
            li
                []
                [ encodedText $"{pair.Header.Date}: "
                  a [ _href $"/post/{markdownFileName pair.Path}" ] [ rawText pair.Header.Title ] ])
        |> Array.toList

    match maybeLimit with
    | Some _ ->
        [ ul [] items
          nav [ _class "post-list-more" ] [ a [ _href "/posts" ] [ encodedText "All Posts →" ] ] ]
    | None -> [ ul [] items ]

let directMarkdownView (path: string) (title: string) (body: string) (extraNodes: XmlNode list) =
    layout path title (rawText body :: extraNodes)

let errorView (title: string) (body: string) (errorCode: int) =
    layout
        ""
        title
        [ div
              [ _class "center" ]
              [ h1 [] [ encodedText "Error "; encodedText (string errorCode) ]
                p [] [ encodedText body ]
                a [ _href "/" ] [ encodedText "Back to home" ] ] ]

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
