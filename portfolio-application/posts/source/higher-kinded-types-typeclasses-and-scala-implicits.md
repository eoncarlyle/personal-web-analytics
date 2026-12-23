---
title: Higher-kinded types, Typeclasses, and Scala Implicits
date: 2026.12.28
---

# Higher-kinded types, Typeclasses, and Scala Implicits

In June I started working on a team that uses Scala and Cats Effect 2. Knowing
F# and Kotlin was very helpful, but Scala is more aggressively functional so
I've needed to learn some new functional programming jargon.

In <a href="/post/uncomfortably-functional-kotlin">"Uncomfortably Functional
Kotlin"</a> I showed the following code:

```kotlin
sealed class IO<A> {
    companion object {
        fun <A> unit(a: A): IO<A> = LiftF { a }
    }

    fun <B> bind(f: (A) -> IO<B>): IO<B> = Bind(this, f)
    fun <B> map(f: (A) -> B): IO<B> = bind { a -> Pure(f(a)) }
    fun <B, C> map2(ma: IO<A>, mb: IO<B>, f: (A, B) -> C): IO<C> =
        ma.bind { a -> mb.bind { b -> LiftF { f(a, b) } } }
}


data class Pure<A>(val a: A) : IO<A>()
data class LiftF<A>(val thunk: () -> A) : IO<A>()
data class Bind<A, B>(
    val m: IO<A>,
    val continuation: (A) -> IO<B>
) : IO<B>()
```

As you can see, the `bind` method on an `IO<A>` accepts a function as its
argument. This function provided to `bind` accepts an `A` and returns an
`IO<B>`. This allows the programmer to write pure functions that carry out IO,
because a `fun <A> run(io: IO<A>): A` evaluates the `thunk` and `continuation`
calls baked into a series of `IO<A>` classes.[^run-definition]

```kotlin
fun main() {
    val client = HttpClient.newBuilder()
        .connectTimeout(Duration.ofSeconds(5))
        .build()

    val request = Pure(
        HttpRequest.newBuilder(URI("https://api.weather.gov/points/40.7614,-73.9508"))
            .header("Content-Type", "application/json")
            .build()
    )
    val response = request.bind { httpRequest -> LiftF { client.send(httpRequest, BodyHandlers.ofString()) } }
    val printBody = response.bind { httpResponse -> LiftF { print(httpResponse.body()) } }
    run(printBody)
}
```

## References 

1. Marco Vermeulen, Rúnar Bjarnason, and Paul Chiusano. 2021. Functional
   Programming in Kotlin. Manning Publications, USA. ISBN: 9781617297168.

[^run-definition]: 
    The `run` definition was adapted from _Functional Programming in Kotlin_ and
    is provided in "Uncomfortably Functional Kotlin"
