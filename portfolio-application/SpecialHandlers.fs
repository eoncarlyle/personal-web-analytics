module SpecialHandlers

open System.IO
open System.Text
open System.Xml
open System.Xml.Linq
open Giraffe
open Giraffe.ViewEngine

open HtmlFormatter
open MarkdownHandlers
open Types
open Views
open Yaml

let error404Msg = "The page that you are looking for does not exist!"
let error500Msg = "Internal server error"

let errorViewHandler errorCode body : HttpHandler =
    let html = errorView "Error Page" body errorCode |> prettyDocument
    publicResponseCaching 60 None >=> htmlString html

let headMethodHandler: Handler = setStatusCode 200

let error404Handler: Handler =
    setStatusCode 404 >=> errorViewHandler 404 error404Msg

let error500Handler: Handler =
    clearResponse >=> setStatusCode 500 >=> errorViewHandler 500 error500Msg

let private formatRssXml (rssNode: XmlNode) : byte array =
    let rawXml = RenderView.AsString.xmlNode rssNode
    let doc = XDocument.Parse(rawXml)
    doc.Declaration <- XDeclaration("1.0", "utf-8", null)

    let settings =
        XmlWriterSettings(
            Encoding = UTF8Encoding(false),
            Indent = true,
            NewLineChars = "\n")

    use ms = new MemoryStream()

    do
        use xw = XmlWriter.Create(ms, settings)
        doc.Save(xw)

    ms.WriteByte(byte '\n')
    ms.ToArray()

let nonHtmlRoutes isStatic baseDirectory =
    let pdfHandler baseDirectory pdfFileName : HttpHandler =
        let pdfPath = Path.Combine(baseDirectory, "WebRoot", "pdf", pdfFileName)
        streamFile true pdfPath None None

    let rssHandler (baseDirectory: string) (baseUrl: string) : HttpHandler =
        let postMarkdownRoot = getPostMarkdownRoot baseDirectory

        let buildRssHandler () : HttpHandler =
            let bytes = rssChannel baseUrl postMarkdownRoot |> formatRssXml
            setHttpHeader "Content-Type" "application/rss+xml; charset=utf-8" >=> setBody bytes

        if isStatic then
            buildRssHandler ()
        else
            warbler (fun _ -> buildRssHandler ())

    [ route "/rss" >=> rssHandler baseDirectory siteUrl
      route "/wedding/julias-game"
      >=> redirectTo true "https://connectionsgame.org/game/?661NPZ"
      route "/wedding/iains-game"
      >=> redirectTo true "https://connectionsgame.org/game/?X5SMRJ"
      route "/pdf/2025-tech-jam-talk"
      >=> pdfHandler baseDirectory "2025-TechJam-BearTerritory.pdf" ]
