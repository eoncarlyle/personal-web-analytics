module HtmlIndent

open System
open System.Text.RegularExpressions

// Block-level tags whose open/close drive indentation. Markdig emits one block per line,
// so counting these per line is enough; no HTML parsing is needed.
let private blockTag =
    Regex(
        @"<(/?)(?:ul|ol|li|blockquote|div|nav|table|thead|tbody|tr|figure|section|details)\b[^>]*>",
        RegexOptions.Compiled
    )

let private liThenParagraph = Regex(@"^(<li[^>]*>)(<p[ >].*)$", RegexOptions.Compiled)

// Cosmetic tag normalisation, applied only to lines outside <pre>.
let private textSegment = Regex(@"(?<=>)[^<]+", RegexOptions.Compiled)

let private selfClose = Regex(@"\s*/>", RegexOptions.Compiled)

// Whitespace left at the inner edges of a joined <p>/<figcaption>/<li>
let private edgeSpace =
    Regex(@"^(<(?:p|figcaption|li)\b[^>]*>)\s+|\s+(</(?:p|figcaption|li)>)$", RegexOptions.Compiled)

let private normalise (line: string) =
    // Quotes need no escaping in text nodes (only in attribute values, which are left alone).
    let unquoted = textSegment.Replace(line, fun m -> m.Value.Replace("&quot;", "\""))

    (selfClose.Replace(unquoted, ">"))
        .Replace("<em>", "<i>")
        .Replace("</em>", "</i>")
        .Replace("&#8617;", "\u21A9\uFE0E") // footnote back-reference: text, not emoji, presentation

let private escapeWith (s: string) = s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")

/// Escape text for an HTML text node or a double-quoted attribute value.
let escape (s: string) = (escapeWith s).Replace("\"", "&quot;")

/// Escape bare ampersands in markup that is otherwise trusted (leaves existing entities alone).
let escapeAmpersands (s: string) = Regex.Replace(s, @"&(?!#?\w+;)", "&amp;")

/// Re-indent block-per-line HTML (e.g. Markdig output). Only the leading whitespace of
/// lines outside <pre> is changed, so <pre> contents are preserved byte-for-byte.
/// `baseLevel` is the nesting level (two spaces each) of the first line.
let indentHtml (baseLevel: int) (html: string) : string =
    let lines =
        // Give <pre> blocks their own lines (Shiki output runs `</pre>` into the next tag).
        // Escaped code can't contain a literal `</pre>`, so this never touches code text.
        html.Replace("\r\n", "\n").Replace("</pre>", "</pre>\n").Replace("<pre", "\n<pre").Split('\n')
        // Loose list items arrive as `<li><p>…` on one line; put the <p> on its own line.
        |> Array.collect (fun l ->
            let m = liThenParagraph.Match(l.Trim())
            if m.Success then [| m.Groups[1].Value; m.Groups[2].Value |] else [| l |])
    let out = Text.StringBuilder()
    let mutable depth = 0
    let mutable inPre = false
    // A <p> or tight <li> whose source text is hard-wrapped across lines: joined into one line.
    let mutable pending: string option = None

    let emit (indent: int) (text: string) =
        if out.Length > 0 then
            out.Append('\n') |> ignore

        out.Append(' ', 2 * indent).Append(text) |> ignore

    let startsBlock (line: string) =
        line.StartsWith "<pre"
        || (let m = blockTag.Match line in m.Success && m.Index = 0)

    let joinedTags = [| "<p", "</p>"; "<figcaption", "</figcaption>" |]

    let needsJoin (line: string) =
        // Inside an unfinished tag (a hand-wrapped attribute list in raw HTML)
        line.LastIndexOf '<' > line.LastIndexOf '>'
        // Hard-wrapped text in <p> / <figcaption>
        || joinedTags
           |> Array.exists (fun (o, c) ->
               (line.StartsWith(o + ">") || line.StartsWith(o + " ")) && not (line.Contains c))
        // Tight list item with text
        || (line.StartsWith "<li"
            && not (line.Contains "</li>")
            && (let m = blockTag.Match line in m.Success && m.Index + m.Length < line.Length))

    let emitBlockLine (line: string) =
        let line = edgeSpace.Replace(normalise line, "$1$2")
        let mutable pos = 0
        let mutable leadingCloses = 0
        let mutable scanningLeading = true
        let mutable net = 0

        for m in blockTag.Matches line do
            let isClose = m.Groups[1].Length > 0
            net <- net + (if isClose then -1 else 1)

            if scanningLeading then
                if isClose && m.Index = pos then
                    leadingCloses <- leadingCloses + 1
                    pos <- m.Index + m.Length
                else
                    scanningLeading <- false

        emit (baseLevel + max 0 (depth - leadingCloses)) line
        depth <- max 0 (depth + net)

    let flush () =
        match pending with
        | Some line ->
            emitBlockLine line
            pending <- None
        | None -> ()

    for raw in lines do
        if inPre then
            out.Append('\n').Append(raw) |> ignore
            inPre <- not (raw.Contains "</pre>")
        else
            let line = raw.Trim()

            if line.Length > 0 then
                match pending with
                | Some p when not (startsBlock line) ->
                    let sep = if p.EndsWith "<br />" || p.EndsWith "<br>" || line.StartsWith "<br" then "" else " "
                    let joined = p + sep + line
                    pending <- Some joined

                    if not (needsJoin joined) then
                        flush ()
                | _ ->
                    flush ()

                    if line.StartsWith "<pre" then
                        emit (baseLevel + depth) line
                        inPre <- not (line.Contains "</pre>")
                    elif needsJoin line then
                        pending <- Some line
                    else
                        emitBlockLine line

    flush ()
    out.ToString()
