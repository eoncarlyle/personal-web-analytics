module Portfolio.App

open System
open System.IO
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Hosting
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging
open Microsoft.Extensions.DependencyInjection
open Giraffe
open Microsoft.AspNetCore.StaticFiles

open SpecialHandlers
open MarkdownHandlers
open Types

let appHandler baseDirectory isStatic =
    let getMethodHandlers = (markdownRoutes isStatic baseDirectory) @ (nonHtmlRoutes isStatic baseDirectory)
    
    choose
        [ HEAD >=> route "/" >=> headMethodHandler
          GET >=> choose getMethodHandlers
          error404Handler ]

let internalErrorHandler =
    fun (ex: Exception) (logger: ILogger) ->
        logger.LogError(ex, "An unhandled exception has occurred while executing the request.")
        error500Handler

let configureApp isStatic (app: IApplicationBuilder) =
    let staticFileOptions = StaticFileOptions()

    let prepareResponse =
        fun (context: StaticFileResponseContext) ->
            let headers = context.Context.Response.Headers
            headers.CacheControl <- "public,max-age=604800"
            headers.Expires <- DateTimeOffset.UtcNow.AddDays(7).ToString("R")

    staticFileOptions.OnPrepareResponse <- prepareResponse

    let env = app.ApplicationServices.GetRequiredService<IWebHostEnvironment>()

    let baseDirectory =
        if isStatic then
            AppContext.BaseDirectory
        else
            env.ContentRootPath

    app
        .UseGiraffeErrorHandler(internalErrorHandler)
        .UseHttpsRedirection()
        .UseStaticFiles(staticFileOptions)
        .UseResponseCaching()
        .UseGiraffe(appHandler baseDirectory isStatic)

let configureServices (services: IServiceCollection) =
    services.AddCors().AddResponseCaching().AddGiraffe() |> ignore

let configureLogging (builder: ILoggingBuilder) =
    builder.AddConsole().AddDebug() |> ignore
    
let getAppArgs args =
    let argList = Array.toList args

    match argList with
    | [ hostAddress; hostPort; dynamicFlag ] ->
        Some
            { HostAddress = hostAddress
              HostPort = hostPort
              IsStatic = not <| dynamicFlag.Equals "--dynamic" }
    | [ hostAddress; hostPort ] ->
        Some
            { HostAddress = hostAddress
              HostPort = hostPort
              IsStatic = true }
    | _ -> None

[<EntryPoint>]
let main args =
    // Intentional unrecoverable failure if incorrect
    let appArgs = getAppArgs args |> Option.get
    let hostAddress = appArgs.HostAddress
    let hostPort = appArgs.HostPort
    let isStatic = appArgs.IsStatic

    let dynamicWebRoot = Path.Combine(Directory.GetCurrentDirectory(), "WebRoot")

    let webRoot =
        if not isStatic && Directory.Exists dynamicWebRoot then
            dynamicWebRoot
        else
            Path.Combine(AppContext.BaseDirectory, "WebRoot")

    let host =
        Host
            .CreateDefaultBuilder(args)
            .ConfigureWebHostDefaults(fun webHostBuilder ->
                webHostBuilder
                    .UseUrls($"http://{hostAddress}:{hostPort}")
                    .UseWebRoot(webRoot)
                    .Configure(Action<IApplicationBuilder>(configureApp isStatic))
                    .ConfigureServices(configureServices)
                    .ConfigureLogging(configureLogging)
                |> ignore)
            .Build()

    let logger = host.Services.GetRequiredService<ILogger<_>>()
    logger.LogInformation("Starting server at {Address}:{Port} (Static: {IsStatic})", hostAddress, hostPort, isStatic)
    host.Run()

    0
