---
title: Higher-kinded types, Typeclasses, and Scala Implicits
date: 2026.12.28
---

# Higher-kinded types, Typeclasses, and Scala Implicits

Since joining a Scala team I've given enough bad, incorrect, or incomplete
definitions for higher-kinded types and typeclasses such that I needed to write
down a closer to correct explanation. That is what I have attempted here.

## Higher-kinded Types

In <a href="/post/uncomfortably-functional-kotlin">"Uncomfortably Functional
Kotlin"</a> I showed the following code, adapted from [_Functional Programming
in Kotlin_](https://www.manning.com/books/functional-programming-in-kotlin):

```kotlin
interface IO<A> {
    companion object {
        fun <A> unit(a: () -> A) = object : IO<A> {
            override fun run(): A = a()
        }
        operator fun <A> invoke(a: () -> A) = unit(a)
    }

    fun run(): A

    fun <B> map(f: (A) -> B): IO<B> =
        object : IO<B> {
            override fun run(): B = f(this@IO.run())
        }

    fun <B> flatMap(f: (A) -> IO<B>): IO<B> =
        object : IO<B> {
            override fun run(): B = f(this@IO.run()).run()
        }
}
```

As you can see, the `flatMap` method on an `IO<A>` accepts a function as its
argument. This function provided to `flatMap` accepts an `A` and returns an
`IO<B>`. This allows the programmer to write pure functions that carry out IO,
because a `fun <A> run(io: IO<A>): A` evaluates the `thunk` and `continuation`
calls baked into a chains of `IO<A>` classes.[^run-definition]

Because `IO<A>` is a monad, it needs that `flatMap` implementation. When
expressed as a method, `flatMap` should have the signature `fun <B> flatMap(f:
(A) -> M<B>): M<B>`. The `fun <T, R> Sequence<T>.flatMap(transform: (T) ->
Sequence<R>): Sequence<R>` for sequences is a more generic version of this, and
`<U> Optional<U> flatMap(Function<? super T,Optional<U>> mapper)` on Java's
`Optional<T>` does the same thing.

But while all of these `flatMap` implementations are correct and the calling
classes implement a monad, the Kotlin and Java type systems do not make this
very useful. We may be able to define a `Monad<A>` interface:

```kotlin
abstract class Monad<A> {
    abstract fun <A, B> flatMap(fa: Monad<A>, f: (A) -> Monad<B>): Monad<B>
}
```

`BasicOption<A>` using that interface is written below, and the return type is
not `BasicOption<A>` but instead `Monad<B>`. This means that any functions or
methods operating on `Monad<A>` would need explicit casts, so you'd
realistically be better off reimplementing specific functionality for every
`Monad<A>`.


```kotlin
class BasicOption<A>(private val value: A?) : Monad<A>() {
    override fun <A, B> flatMap(fa: Monad<A>, f: (A) -> Monad<B>): Monad<B>  =
        (if (null != this.value) {
            BasicOption(f(value as A) as B)
        } else {
            BasicOption<A>(null)
        }) as Monad<B>
}
```

We don't have this problem in Scala, as `flatMap` returns a `BasicOption[B]`:

```scala
trait Monad[F[_]] {
  def flatMap[A, B](fa: F[A])(f: A => F[B]): F[B]
}

case class BasicOption[A](value: A)

object BasicOptionFlatMap extends Monad[BasicOption] {
  def flatMap[A, B](fa: BasicOption[A])(f: A => BasicOption[B]): BasicOption[B] =
    if (fa.value != null) f(fa.value)
    else BasicOption(null.asInstanceOf[B])
}
```

The `flatMap` definitions in both languages look superficially similar, but the
`F[_]` in the Scala trait is what allows `flatMap` to preserve the `BasicOption`
type. The `F` in `F[_]` is a type _constructor_ like `BasicOption` rather than
an actual type like `BasicOption[String]`. As long as the `F` used in a `Monad`
is a generic, the Scala type system can use that `F` to specify the most
specific return type known at the call site. But Kotlin and Java don't support
operations on type constructors, so the `Monad<A>` is the best those languages
can do. 

Functional programming is possible without higher-kinded types, but there is an
analogy with generics in that generics prevent re-implementing the same
functions and methods that are completely equivalent other than type. Don Syme,
the creator of F#, [opposes their introduction to the
language](https://dsyme.net/2021/09/09/my-position-on-type-classes/). One of the
reasons he provided was the following:

> Adding type-level programming of any kind can lead to communities where the
> most empowered programmers are those with deep expertise in certain kinds of
> highly abstract mathematics (e.g. category theory or abstract algebra).
> Programmers uninterested in this kind of thing are disempowered. 

This is a pretty fair take. It isn't asking too much to avoid exceptions, work
in pure functions whenever possible, and use discriminated unions to model your
problem. But higher-kinded types do feel like a step too far for those who
haven't already consumed the functional programming Kool-aid. And just as the
curse of the monad states that you lose the ability to explain monads once you
understand them, it seems that understanding category theory curses the
programmer to make explanations about category theory that only make sense to
those who already understand the topic. 

## Scala Typeclasses and Implicit Woes

It is possible to learn Scala completely and never read the world 'typeclass',
but when a trait both has a generic type and the implementations of the trait
are created with `implicit val` assignments, said trait is a typeclass.[^traits]

The `Ordering[T]` in the standard library is a typeclass:

```scala
trait Ordering[T] extends Comparator[T] with PartialOrdering[T] with Serializable {
  //...
  def compare(x: T, y: T): Int
  //...
}
```

If we have a `Person` class, `personOrdering` implements `Ordering[T]` by using
the `age` field of a `Person`.

```scala
case class Person(name: String, age: Int)

implicit val personOrdering: Ordering[Person] = Ordering.by(_.age)
```

If the standard library sort method was something like `def sorted[B >: A](ord:
Ordering[B]): List[A]`, you'd still need to explicitly specify `ord` even
though there should only ever be one `Ordering[T]` implementation for a given
`T`; there isn't a point in be some `implicit val alternativePersonOrdering:
Ordering[Person]`.[^lower-bound] So Scala's way to handle this is to
_implicitly_ pass the typeclass implementation, and this is why the `sorted`
signature is `def sorted[B >: A](implicit ord: Ordering[B]): List[A]`. 

```scala
val people = List(Person("Bob", 30), Person("Alice", 25))
people.sorted // List(Person(Alice, 25), Person(Bob, 30)) 
```

The `implicit` on the `ord` in `sorted` means that the compiler searches for an
in-scope `Ordering[Person]` for the `ord` parameter. I understand the logic
behind this, but because an implicit value can be defined in a different
package, adding an import can change program behaviour in a non-obvious way by
changing which argument is used for implicit parameters.

This is a rather unsettling language design decision because it makes a program
less legible. Immutability, pure functions, and effect systems make it more
obvious where state can change. Implicits muddy the water by making function
behaviour dependent on surrounding function definitions in a way that compares
unfavourably to React's `useContext`.


```jsx
import { createContext, useContext } from 'react';

const ThemeContext = createContext(null);

function Panel({ title, children }) {
  const theme = useContext(ThemeContext);
  const className = 'panel-' + theme;
  return (
    <section className={className}>
      <h1>{title}</h1>
      {children}
    </section>
  )
}

function MyApp() {
  return (
    <ThemeContext value="dark">
      <Panel title="Welcome" />
    </ThemeContext>
  )
}
```

[^traits]: These are equivalent to interfaces in most languages.
[^lower-bound]: The `:>` represents a lower type bound. From the [_Tour of
    Scala_](https://docs.scala-lang.org/tour/lower-type-bounds.html): "The term
    `B >: A` expresses that the type parameter B or the abstract type B refer to
    a supertype of type A. In most cases, A will be the type parameter of the
    class and B will be the type parameter of a method." This isn't that
    important here because `A` and `B` are the same type (`Person`), but these
    type constraints allow for greater flexibility than a `def sorted[A]:
    List[A]` would provide.
