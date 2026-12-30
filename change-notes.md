
> All of the issues have been fixed, built (0 warnings, 0 errors), and verified against the running server across all 41 HTML routes, /rss, and error pages:
>
> ### Summary of Changes
>
> 1. AngleSharp-backed HTML5 DOM normalization & pretty-printing (portfolio-application/HtmlFormatter.fs)
>     - Replaced the handwritten StringBuilder / tag-list walker with AngleSharp's HTML5 HtmlParser, NodeFlags, and HtmlMarkupFormatter.Instance.
>     - Uses AngleSharp.Dom.NodeFlags (SelfClosing, LiteralText, LineTolerance, Special, SvgMember, MathMember) to distinguish block containers, phrasing runs, void elements, and
>       verbatim elements (<pre>, <code>, <script>, <style>, <textarea>, <svg>, <math>), preserving all 59 Shiki code blocks byte-for-byte while keeping adjacent inline elements
>       (<i>e</i><sup>...</sup>, footnote links, punctuation) tight without introducing extra whitespace.
>     - Replaces the raw .Replace("&#8617", "&#8617&#65038") and .Replace("<em>", "<i>") string surgery with DOM-level normalization (a.footnote-back-ref variation selector \uFE0E and
>       <em> → <i> outside <pre>/<code>).
>
> 2. Fixed Shiki.styleOverride clobbering code snippets (portfolio-application/Shiki.fs)
>     - Uses AngleSharp to set style directly on the pre.shiki element (pre.SetAttribute("style", ...)) rather than string-replacing across the entire code block HTML (fixing the
>       corrupted JS snippet on /post/new-syntax-highlighting).
>
> 3. Typed Giraffe.ViewEngine post lists & valid RSS XML (portfolio-application/Views.fs, Yaml.fs, SpecialHandlers.fs)
>     - Replaced string-interpolated <ul>/<li>/<nav> post lists with Views.postListNodes so characters like AT&T serialize properly as AT&amp;T while preserving inline markup in titles.
>     - Stripped HTML tags from <item><title> in /rss via withoutTags, escaped ]]> in CDATA, normalized/formatted RSS item HTML fragments, and formatted /rss via XDocument / XmlWriter
>       with <?xml version="1.0" encoding="utf-8"?>.
>
> 4. <head> cleanup & startup pre-rendering (portfolio-application/Views.fs, MarkdownHandlers.fs, SpecialHandlers.fs)
>     - Removed the two unused fonts.googleapis.com / fonts.gstatic.com preconnect links and updated the SVG favicon type to image/svg+xml.
>     - Passed the known route path directly into markdownFileHandler so static mode (isStatic = true) renders, formats, and UTF-8 encodes every page (and /rss + 404/500 pages) once at
>       startup instead of per request.
>
> 5. Markdown & project cleanup (portfolio-application/portfolio-website.fsproj, Types.fs, Program.fs, scripts.md, posts/source/basic-monte-carlo-chemical-simulations-in-f-sharp.md)
>     - Unwrapped the three multi-line <figure> alt attributes in basic-monte-carlo-chemical-simulations-in-f-sharp.md.
>     - Removed leftover .cshtml / posts\2026\img.png project items and unused RazorRenderPair / ViewData / Roots types.
>     - Updated Program.fs to serve ./WebRoot directly when --dynamic is passed (falling back to AppContext.BaseDirectory/WebRoot), and updated scripts.md to net10.0.
>
