module HtmlFormatter

open System
open System.IO
open System.Text
open AngleSharp.Dom
open AngleSharp.Html
open AngleSharp.Html.Parser
open Giraffe.ViewEngine

let private parser = HtmlParser()
let private formatter = HtmlMarkupFormatter.Instance

let inline private isAsciiHtmlSpace (c: char) =
    c = ' ' || c = '\t' || c = '\n' || c = '\r' || c = '\f'

let private isAllAsciiHtmlSpace (s: string) =
    let mutable i = 0
    let mutable allSpace = true

    while i < s.Length && allSpace do
        if not (isAsciiHtmlSpace s[i]) then
            allSpace <- false

        i <- i + 1

    allSpace

let private collapseAsciiSpaces (s: string) =
    if String.IsNullOrEmpty s then
        s
    else
        let sb = StringBuilder(s.Length)
        let mutable inSpace = false

        for i = 0 to s.Length - 1 do
            let c = s[i]

            if isAsciiHtmlSpace c then
                if not inSpace then
                    sb.Append(' ') |> ignore
                    inSpace <- true
            else
                sb.Append(c) |> ignore
                inSpace <- false

        sb.ToString()

let private isVoid (el: IElement) =
    el.Flags.HasFlag(NodeFlags.SelfClosing)

let private isVerbatim (el: IElement) =
    el.Flags.HasFlag(NodeFlags.LiteralText)
    || el.Flags.HasFlag(NodeFlags.LineTolerance)
    || el.Flags.HasFlag(NodeFlags.SvgMember)
    || el.Flags.HasFlag(NodeFlags.MathMember)
    || el.LocalName = TagNames.Code

let private isInlineSpecial (el: IElement) =
    el.LocalName = TagNames.Br
    || el.LocalName = TagNames.Wbr
    || el.LocalName = TagNames.Img
    || el.LocalName = TagNames.Time
    || el.LocalName = TagNames.Button
    || el.LocalName = TagNames.Input
    || el.LocalName = TagNames.Select
    || el.LocalName = TagNames.Textarea

let private isBlockElement (el: IElement) =
    (el.Flags.HasFlag(NodeFlags.Special) && not (isInlineSpecial el))
    || el.LocalName = TagNames.Dialog
    || el.LocalName = TagNames.Fieldset

let private isBrNode (node: INode) =
    match node with
    | :? IElement as el -> el.LocalName = TagNames.Br
    | _ -> false

let private writeIndent (writer: TextWriter) (indent: int) =
    for _ = 1 to indent do
        writer.Write("  ")

let private normalizeDom (root: IParentNode) (ownerDoc: IDocument) =
    for backRef in root.QuerySelectorAll("a.footnote-back-ref") |> Seq.toArray do
        if backRef.TextContent = "\u21A9" then
            backRef.TextContent <- "\u21A9\uFE0E"

    for em in root.QuerySelectorAll("em") |> Seq.toArray do
        if isNull (em.Closest("pre, code")) then
            let italic = ownerDoc.CreateElement(TagNames.I)

            for attr in em.Attributes do
                italic.SetAttribute(attr.NamespaceUri, attr.Name, attr.Value)

            while not (isNull em.FirstChild) do
                italic.AppendChild(em.FirstChild) |> ignore

            em.Replace(italic)

let rec private renderInlineNodes (writer: TextWriter) (trimOuter: bool) (nodes: INode array) =
    let len = nodes.Length

    for i = 0 to len - 1 do
        match nodes[i] with
        | :? IText as textNode ->
            let mutable s = collapseAsciiSpaces textNode.Data

            let trimStart =
                (trimOuter && i = 0) || (i > 0 && isBrNode nodes[i - 1])

            let trimEnd =
                (trimOuter && i = len - 1) || (i + 1 < len && isBrNode nodes[i + 1])

            if trimStart && s.StartsWith(' ') then
                s <- s.Substring(1)

            if trimEnd && s.EndsWith(' ') then
                s <- s.Substring(0, s.Length - 1)

            if s.Length > 0 then
                writer.Write(HtmlMarkupFormatter.EscapeText(s))
        | :? IComment as comment ->
            writer.Write(formatter.Comment(comment))
        | :? IElement as el when isVoid el ->
            writer.Write(formatter.OpenTag(el, true))
        | :? IElement as el when isVerbatim el ->
            el.ToHtml(writer, formatter)
        | :? IElement as el ->
            writer.Write(formatter.OpenTag(el, false))
            let children = el.ChildNodes |> Seq.toArray
            renderInlineNodes writer false children
            writer.Write(formatter.CloseTag(el, false))
        | node ->
            node.ToHtml(writer, formatter)

let private renderInlineRunToString (nodes: INode array) : string =
    // Trim leading/trailing pure-whitespace text nodes first so element edges are clean
    let mutable startIdx = 0
    let mutable endIdx = nodes.Length - 1

    while startIdx <= endIdx
          && (match nodes[startIdx] with
              | :? IText as t -> isAllAsciiHtmlSpace t.Data
              | _ -> false) do
        startIdx <- startIdx + 1

    while endIdx >= startIdx
          && (match nodes[endIdx] with
              | :? IText as t -> isAllAsciiHtmlSpace t.Data
              | _ -> false) do
        endIdx <- endIdx - 1

    if startIdx > endIdx then
        ""
    else
        use sw = new StringWriter()
        renderInlineNodes sw true nodes[startIdx..endIdx]
        sw.ToString()

type private ChildGroup =
    | BlockChild of INode
    | InlineRun of INode array

let private groupChildren (children: INode array) : ChildGroup list =
    let groups = ResizeArray<ChildGroup>()
    let inlineBuf = ResizeArray<INode>()

    let flushInline () =
        if inlineBuf.Count > 0 then
            groups.Add(InlineRun(inlineBuf.ToArray()))
            inlineBuf.Clear()

    for child in children do
        match child with
        | :? IElement as el when isBlockElement el ->
            flushInline ()
            groups.Add(BlockChild child)
        | :? IComment ->
            flushInline ()
            groups.Add(BlockChild child)
        | _ ->
            inlineBuf.Add(child)

    flushInline ()
    groups |> Seq.toList

let private isNavWithElementLinksOnly (el: IElement) (children: INode array) =
    el.LocalName = TagNames.Nav
    && children
       |> Array.forall (fun n ->
           match n with
           | :? IElement -> true
           | :? IComment -> true
           | :? IText as t -> isAllAsciiHtmlSpace t.Data
           | _ -> false)

let rec private renderBlockNode (writer: TextWriter) (indent: int) (node: INode) =
    match node with
    | :? IComment as comment ->
        writeIndent writer indent
        writer.Write(formatter.Comment(comment))
    | :? IElement as el when isVoid el ->
        writeIndent writer indent
        writer.Write(formatter.OpenTag(el, true))
    | :? IElement as el when isVerbatim el ->
        writeIndent writer indent
        el.ToHtml(writer, formatter)
    | :? IElement as el ->
        let children = el.ChildNodes |> Seq.toArray

        if children.Length = 0 then
            writeIndent writer indent
            writer.Write(formatter.OpenTag(el, false))
            writer.Write(formatter.CloseTag(el, false))
        elif isNavWithElementLinksOnly el children then
            writeIndent writer indent
            writer.Write(formatter.OpenTag(el, false))

            for child in children do
                match child with
                | :? IText -> ()
                | _ ->
                    writer.Write('\n')
                    renderBlockNode writer (indent + 1) child

            writer.Write('\n')
            writeIndent writer indent
            writer.Write(formatter.CloseTag(el, false))
        else
            let hasBlockChild =
                children
                |> Array.exists (fun n ->
                    match n with
                    | :? IElement as c -> isBlockElement c
                    | _ -> false)

            if hasBlockChild then
                writeIndent writer indent
                writer.Write(formatter.OpenTag(el, false))

                for group in groupChildren children do
                    match group with
                    | BlockChild blockNode ->
                        writer.Write('\n')
                        renderBlockNode writer (indent + 1) blockNode
                    | InlineRun inlineNodes ->
                        let rendered = renderInlineRunToString inlineNodes

                        if rendered.Length > 0 then
                            writer.Write('\n')
                            writeIndent writer (indent + 1)
                            writer.Write(rendered)

                writer.Write('\n')
                writeIndent writer indent
                writer.Write(formatter.CloseTag(el, false))
            else
                writeIndent writer indent
                writer.Write(formatter.OpenTag(el, false))
                let rendered = renderInlineRunToString children
                writer.Write(rendered)
                writer.Write(formatter.CloseTag(el, false))
    | other ->
        writeIndent writer indent
        other.ToHtml(writer, formatter)

let private renderNodeList (writer: TextWriter) (indent: int) (nodes: INode array) =
    let mutable first = true

    for group in groupChildren nodes do
        match group with
        | BlockChild blockNode ->
            if not first then
                writer.Write('\n')

            renderBlockNode writer indent blockNode
            first <- false
        | InlineRun inlineNodes ->
            let rendered = renderInlineRunToString inlineNodes

            if rendered.Length > 0 then
                if not first then
                    writer.Write('\n')

                writeIndent writer indent
                writer.Write(rendered)
                first <- false

/// Parse and pretty-print a full HTML5 document string while preserving
/// syntax-highlighted code blocks and inline phrasing whitespace.
let prettyHtml (rawHtml: string) : string =
    use doc = parser.ParseDocument(rawHtml)
    normalizeDom doc doc

    use sw = new StringWriter()
    sw.NewLine <- "\n"

    if not (isNull doc.Doctype) then
        sw.Write(formatter.Doctype(doc.Doctype))
        sw.Write('\n')

    if not (isNull doc.DocumentElement) then
        renderBlockNode sw 0 doc.DocumentElement
        sw.Write('\n')

    sw.ToString()

/// Render a Giraffe.ViewEngine document node as a formatted HTML5 document string.
let prettyDocument (document: XmlNode) : string =
    RenderView.AsString.htmlDocument document |> prettyHtml

/// Normalize and pretty-print an HTML5 body fragment (e.g. for RSS item descriptions).
let prettyFragment (rawFragment: string) : string =
    use doc = parser.ParseDocument($"<!DOCTYPE html><html><body>{rawFragment}</body></html>")

    if isNull doc.Body then
        rawFragment
    else
        normalizeDom doc.Body doc
        use sw = new StringWriter()
        sw.NewLine <- "\n"
        let children = doc.Body.ChildNodes |> Seq.toArray
        renderNodeList sw 0 children
        sw.ToString()
