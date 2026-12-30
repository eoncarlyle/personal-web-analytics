---
title: Basic Monte Carlo Chemical Simulations in F#
date: 2026.12.15
---

# Basic Monte Carlo Chemical Simulations in F#

While studying for an undergrad degree in chemical engineering, I seriously
thought about continuing on to a Ph.D. In retrospect, I never had a great
argument for why a doctoral program would be the best use of my mid-to-late
twenties, but in my sophomore year I was looking for the research experience I
needed for a graduate school resume. I enjoyed thermodynamics[^chem-4501], so I
started talking to professors at my university who were doing research in the
field. Eventually Professor Siepmann took a flyer on me, and I joined his
computational thermodynamics [research
laboratory](https://siepmann.chem.umn.edu/) in April of 2018.

I knew very little about computing before joining the lab, and it was something
of a "baby bird pushed out of the nest" experience. My first text editor was
Vim, the main simulation program would segfault if you gave it a bad
configuration, and I burned a lot of simulation time with amateur shell
scripting mistakes. But the computing part of the experience had a tight
feedback loop, because I could learn something in the morning and use it to fix
a problem that afternoon. And much of what I learned was driven by "how can I
make this faster and more reliable?" or "why have the last five things I've done
to prevent this error not worked?", making me more motivated to learn than if I
was in a normal introductory computer science class. Even mundane things like
replacing manual Excel wrangling with robust analysis scripts felt magical.

In computational chemistry, computing is just a means of getting research
results, and the longer I was in the lab, the more I enjoyed the computing and
the less I enjoyed the actual science. This is in part why I ended up in the
software world. But I wouldn't have the career that I do without the Siepmann
lab, so I have real nostalgia for my time in computational chemistry. Sergey
Tihon's [2026 F# Advent
Calendar](https://sergeytihon.com/2026/10/25/f-advent-calendar-in-english-2026/)
was a great excuse to walk down memory lane and implement a basic chemical
simulation in my beloved F#, which I've done in
[this repository](https://github.com/eoncarlyle/fsharp-advent-2026).

## Brief Detour into Chemical Simulation Theory

Before I talk about my program, we need some background on Monte Carlo chemical
simulations. This comes with the caveat that I can't do the topic justice in
a few paragraphs.[^caveats] Chemical simulations allow us to learn things about
molecules that would be nearly impossible to observe experimentally: they can
show molecular movements and positions that answer important questions like "why
does this drug compound bind to this protein?" or "why is one solvent better than
another at extracting biofuel?".

To carry out a simulation with multiple molecules we need a model for
how they interact with one another. A simple model is the Lennard-Jones
potential:

<figure>
  <img src="/images/lennard-jones-equation.svg" alt="Equation of the Lennard-Jones Potential, V_LJ(r) = 4ε[(σ/r)^12−(σ/r)^6]" style="max-width: 40%;">
  <figcaption class="caption">Lennard-Jones Intermolecular Potential</figcaption>
</figure>

In the equation above, _r_ is the distance between molecules, while _ε_ and _σ_
are constants that are fitted from experimental data. For argon gas _ε_ is
roughly 0.0103 eV and _σ_ is 0.34 nm. Referencing the plot below, at distances
greater than _σ_ the value of _V_<sub>LJ</sub> is negative so there is
attraction between the molecules, but the attraction tapers off to zero at large
distances. When closer than _σ_, molecules repel each other as shown by the
positive energy. While the Lennard-Jones potential is an approximation, it is a
reliable for argon near room temperature and pressure making it an
appropriate choice for the simulation.

<figure>
  <img src="/images/lennard-jones-potential.svg" alt="Plot of the Lennard-Jones potential" style="max-width: 75%;">
  <figcaption class="caption">Plot of the Lennard-Jones Potential</figcaption>
</figure>

But once you have an intermolecular potential, how do you use it? In 1953, five
scientists at the Los Alamos National Laboratory were the first to use Monte
Carlo sampling in molecular simulations. They published their work as the
seminal paper _Equation of State Calculations by Fast Computing Machines_,
commonly referred to as the Metropolis paper.[^teller] The method goes like
this:[^md]

1. Arrange your molecules as coordinates in space. 

2. Use an intermolecular potential to sum up the energy of every pair of
molecules in the simulation.

3. Randomly pick one molecule and move it to a new location by multiplying a
random number between -1 and 1 by a maximum displacement.

4. If the calculated energy of the new position is lower than the old energy,
keep the new position. If the new energy is higher, generate a random number
between 0 and 1. Then calculate −Δ<i>E</i>/<i>k</i><sub>B</sub><i>T</i> and 
raise _e_ to that power; Δ<i>E</i> is the energy change, <i>k</i><sub>B</sub> is
the Boltzmann constant, and _T_ is the absolute temperature in kelvin. If that
value is _larger_ than the random number just created, accept the new position.
Otherwise keep the old position.

5. Repeat steps 3 and 4.

The acceptance factor _e_<sup>-Δ<i>E</i>/<i>k</i><sub>B</sub><i>T</i></sup>
reflects the Boltzmann distribution, which states that the probability that a
system is in state _i_ is proportional to
_e_<sup>-<i>E<sub>i</sub></i>/<i>k</i><sub>B</sub><i>T</i></sup>, where
<i>E<sub>i</sub></i> is the energy of state _i_.

Together, steps 3 and 4 constitute a Monte Carlo move, specifically a
_translational_ move in which the program attempts to displace a
molecule through space.[^linalg] While the Metropolis paper only implemented
translational moves, later research introduced volume moves where the program
attempts to change the volume that is simulated.[^volume-moves]

The last piece of simulation theory to address is how bulk material is
simulated. A basketball contains roughly 10<sup>23</sup> gas molecules, which is
far too many to simulate. The trick to simulate bulk material is to
simulate only a few hundred molecules in a box, but let molecules close to the
box edges interact with those on the opposite edge. This is called a _periodic boundary
condition_ and is best shown with a diagram:

<figure>
  <img src="/images/periodic-boundary-conditions.svg" alt="Diagram showing a grid of the same two-dimensional box repeated in space. There are three molecules in the box, and two molecules at opposite edges of the box are shown as interacting with one another." style="max-width: 50%;">
  <figcaption class="caption">Diagram of Periodic Boundary Conditions</figcaption>
</figure>

So if the simulation box was 10 nm by 10 nm with a molecule at (0, 0) and a
molecule at (9, 9), the intermolecular potential would be calculated not as if
they were √(2×9<sup>2</sup>) nm apart, but rather √2 nm: we act as if there is a
repeated image of the simulation box corner-to-corner such that (0, 0) is
adjacent to the (9, 9). And while I've used two dimensions here, this
generalises to three dimensions. The periodic boundary conditions put a ceiling
on how far away you can model intermolecular interactions, because otherwise a
molecule would "feel" itself which isn't very accurate. This can be compensated
for with tail corrections, but this section is already too long to get into
them.

What I have been working on for the last few weeks is a simulation of argon gas
where the temperature, pressure, and number of molecules are fixed in a given
simulation. This is called an isothermal-isobaric or _NpT_ simulation, and
because volume moves change the size of the simulation box, I can compare the
average simulation volume against the well-established experimental data we have
for argon gas. The program isn't yet able to reproduce the experimental data but
I don't think I'm far from fixing the remaining issues.

## Software Commentary

With the science out of the way, let's turn our attention to the software
engineering. F# isn't a natural choice for Monte Carlo chemical simulations
because such simulations are CPU bound. Monte Carlo simulations use file I/O to display
intermediate or final results, but this is a small fraction of the simulation's
wall-clock time. The hardware portability benefits of a runtime like the JVM or
CLR aren't relevant because the hardware is generally picked for the simulation
workload.

Another point against garbage-collected runtimes is that the amount of memory
required to run these simulations is known when they begin: you can load the
relevant molecular positions and parameters into an array at the outset and make
in-place changes during the simulation. Perhaps you'll want a data structure to
hold simulation results and statistics, but because the number of simulation
cycles is fixed at the start, this too can be allocated ahead of time. While
garbage collection is helpful for interactive programs that cannot predict how
much memory they will need, GC comes with few upsides for molecular simulations.
The Fortran that many Monte Carlo chemical simulations are written in didn't
even support dynamic memory allocation until 1991.

It may not be the idiomatic functional programming way, but for performance
reasons I used preallocated buffers and mutable state to prevent unnecessary
heap allocations in the simulation loop. During successful translational moves
one element of the molecular positions array is changed, and when a volume move
succeeds, every single molecular position is rescaled. There can be well over
100,000 position changes and 1,000 volume changes in a given simulation, so
reallocating a new position array for each successful move would allocate a new
array thousands of times.


```fsharp
    // val sc: SimulationConstants
    member this.monteCarloLoop(positions: Positions) =
        let mutable boxLength = sc.InitialBoxLength
        let stats = SimulationStatistics(sc.Cycles)

        //...

        let energyPositions =
            { Positions = positions
              Energy = energy boxLength positions
              VolumeMovePositionBuffer =
                Array.map
                    (fun _ ->
                        { X = 0.0<nm>
                          Y = 0.0<nm>
                          Z = 0.0<nm> })
                    positions }

        for cycle in 1 .. sc.Cycles do
            // Main simulation loop
```

`SimulationStatistics.boxLengthTimeseries` is instantiated as `[| for _ in
1..cycles -> 0.0<nm> |]`, so updates to the time series represent mutable state
stored in `stats`. The `VolumeMovePositionBuffer` is populated during volume
move attempts; if the attempt is successful the mutable
`energyPositions.Positions` is overwritten with the new, rescaled positions.
Calculating `energyPositions.Energy` ahead of time is also helpful. If a move
fails we shouldn't recalculate the energy because we already know what it is.
When a move succeeds we save the energy we calculated into
`energyPositions.Energy` for future use.

The program runs multiple single-threaded simulations simultaneously rather than
trying to run a single simulation across multiple threads, and this is because
of how Monte Carlo simulations use random numbers. A sequence of lower random
numbers will result in more move acceptances because
_e_<sup>-Δ<i>E</i>/<i>k</i><sub>B</sub><i>T</i></sup> must exceed the generated
random number for the move to succeed. As a result, the seed used in the random
number generator itself impacts the simulation, so Monte Carlo results need to
be averaged across replications with different random number seeds. Given that a
single simulation isn't very useful on its own and that confidence intervals
narrow with additional replications, there isn't that much to gain from running
a single simulation across multiple threads.[^sequential]

Before this project, I didn't have a reason to use F# units of measure. When I
was learning the language I was a little put off by units of measure because
they're a lot more concrete than nearly any other language concept that comes to
mind. When I first wrote the translational move logic I wrote `wrongUnits` and
tried to use it as a `float<nm>`. But because `existingDimension` and
`sc.CutoffRadius` are both `float<nm>`, the compiler caught my mistake as 
`wrongUnits` was a `float<nm ^ 2>`.

```fsharp
let wrongUnits = existingDimension * (rand - 0.5) * sc.CutoffRadius
let correct = existingDimension + (rand - 0.5) * sc.CutoffRadius
```

I'm now much more sold on this being a language-level feature. Baking units into
a `type LengthNm = { Length: float }` requires dedicated `LengthNm` functions
instead of using anything that already uses `float`: the assignment `let d = abs
d % boxLength` uses both standard library `abs` and the `float<nm>` unit of
measure in `boxLength` and this is a lot less annoying than having to write some
generic `abs'<'a>`.

Statements like `let beta = 1.0 / (kB * sc.Temperature)` would be much harder to
replace with hand-rolled units of measure because the units of the denominator
are _eV_, and the compiler is unfazed by the inferred `float</eV>`. There are a
couple of places where I need to write `a * a * a` rather than `a ** 3` because
`**` does not preserve units, but now that I'm writing about this I might
be able to fix this with generics in units.

I didn't want performance to be an afterthought, so I used `BenchmarkDotNet` and
the free trial of JetBrains dotTrace to keep an eye on performance.
`LJPotentials.Pairwise` is called at least a hundred times when evaluating a
single Monte Carlo move, so small changes to its performance can have a large
impact. This method evaluates the Lennard-Jones potential from the equation in the
theory section, so it needs to calculate both (_σ_/_r_)<sup>12</sup> and
(_σ_/_r_)<sup>6</sup>. Originally I called `pown` twice, but then I changed the
method to calculate (_σ_/_r_)<sup>6</sup> once and square it. I committed `d47e311` and re-ran my benchmarks:

```diff
//  git show d47e311 Program.fs
 type LJPotentials(ε: float<eV>, σ: float<nm>, rCutoff: float<nm>) =
     interface Potentials with
         member this.Pairwise(r: float<nm>) : float<eV> =
-            (σ / r) |> fun m -> 4.0 * ε * ((pown m 12) - (pown m 6))
+            let a = pown (σ / r) 6
+            4.0 * ε * (a * a - a)
//...
```

Between those two commits the average operation time went from (9.71 ± 0.016) s
to (8.94 ± 0.034) s, taking almost 8% less time.[^ranges] Given that
_a_<sup>12</sup> = _a_<sup>6</sup> × _a_<sup>6</sup> and that multiplication is a
single CPU instruction this isn't that surprising in retrospect.

I thought I was careful about avoiding heap allocations in the
simulation loop, but profiling with dotMemory showed that my `translate`
function was responsible for tens of megabytes of heap allocations for short
simulations that took less than two minutes to run. At `334a06b`, `translate`
defined `naiveTranslation` as part of evaluation:[^maybe-bug]

```fsharp
let translate (existingDimension: float<nm>) (rand: float) =
    let naiveTranslation =
        (existingDimension + 2.0 * (rand - 0.5) * sc.MaximumTranslationMovement) % boxLength

    if naiveTranslation < 0.0<nm> then
        boxLength - naiveTranslation
    else
        naiveTranslation

let originalMolecule = energyPositions.Positions[selectedMolIdx]
let u0 = energyPositions.Energy

let translatedMolecule =
    { X = translate originalMolecule.X randX
      Y = translate originalMolecule.Y randY
      Z = translate originalMolecule.Z randZ }
```

The JetBrains Rider CIL decompiler showed that the `naiveTranslation` definition
required an allocation on the heap for a `FSharpFunc<'T, 'U>` closure, showing
up as `translate@225` in the decompilation:

```csharp
    internal BasicNpt.TranslationMoveOutcome translationalMcMove(
      int selectedMolIdx,
      double boxLength,
      BasicNpt.EnergyPositions energyPositions)
    {
      //...
      FSharpFunc<double, FSharpFunc<double, double>> translate = (FSharpFunc<double, FSharpFunc<double, double>>) new BasicNpt.translate@225(this, boxLength);
      BasicNpt.Position originalMolecule = energyPositions.Positions@[selectedMolIdx];
      double u0 = energyPositions.Energy@;
      BasicNpt.Position translatedMolecule = new BasicNpt.Position(
          FSharpFunc<double, double>.InvokeFast<double>(translate, originalMolecule.X@, randX), 
          FSharpFunc<double, double>.InvokeFast<double>(translate, originalMolecule.Y@, randY),
          FSharpFunc<double, double>.InvokeFast<double>(translate, originalMolecule.Z@, randZ));
      //...
```

Once I changed `naiveTranslation` to be a seperate function outside of
`translate`, the repeated sawtooth heap pattern was replaced with a stable 1.5
MB in generation zero by the end of the simulation. Surprisingly,
BenchmarkDotNet did not show a meaningful performance difference between
`334a06b` and the subsequent `aabd171`. Perhaps this is because less than 64 MB
of heap allocations per minute in `334a06b` is paltry for the CLR GC.

## Future Work

I'm not sure how much more work I will do on the simulation after I publish this
article, but I should actually replicate argon's thermodynamic properties before
making any other substantial changes. I think my issue is that I am not
adjusting the maximum translation and volume move size based on move acceptance 
rate; smaller move sizes are more likely to succeed, but if a move never fails
then the simulation isn't sampling the possible states aggressively enough.

Compared with Monte Carlo chemical simulations used in research, this is a toy
model. [Real simulation
programs](https://github.com/SiepmannGroup/MCCCS-MN_v25.1) have to deal with
more complicated potentials than Lennard-Jones, multiple molecule types, and
many other complications. They also allow for continuing a simulation after it
has stopped by saving molecular positions and simulation statistics in files,
which might be worth implementing to prevent avoidable simulation re-runs during
development.

## References

1. Daan Frenkel and Berend Smit. 2002. Understanding Molecular Simulation: From
   Algorithms to Applications (2nd ed.). Academic Press, San Diego, CA.

2. Grimlock. 2007. File:Limiteperiodicite.svg (Scheme of periodic tiles for
   space). (August 5, 2007). Wikimedia Commons. Adapted rather than used
   directly.

3. John Reid. 1992. The advantages of Fortran 90. Computing 48, 3–4 (Sept.
   1992), 219–238.

4. M\. Scott Shell. 2019. ChE 210D: Principles of Modern Molecular Simulation
   Methods. Course website, Department of Chemical Engineering, University of
   California, Santa Barbara.

5. Nicholas Metropolis, Arianna W\. Rosenbluth, Marshall N\. Rosenbluth, Augusta
   H\. Teller, and Edward Teller. 1953. Equation of State Calculations by Fast
   Computing Machines. The Journal of Chemical Physics 21, 6 (June 1953),
   1087–1092\.

6. TimeStep89. 2020. File:Graph of Lennard-Jones potential.png (Graph of the
   Lennard-Jones potential: interaction energy as a function of the particle
   distance). Adapted rather than used directly.

[^chem-4501]: This CHEM-4501 class has a set of excellent lectures from
    Professor Chris Cramer that are available here: [part
    1](https://www.youtube.com/playlist?list=PLkNVwyLvX_THU2_546uTLwxnCOhQmnkbf),
    [part
    2](https://www.youtube.com/playlist?list=PLkNVwyLvX_TGX40SR8dppBa3U66lano-s)

[^caveats]: It has been five years since I last used this knowledge, so I
    might make some mistakes or gross oversimplifications in this explainer. 

[^md]: If this seems more complicated than numerically integrating Newton's
    equations of motion then what you're thinking of is a different molecular
    simulation technique called [Molecular
    Dynamics](https://en.wikipedia.org/wiki/Molecular_dynamics), which is better
    than Monte Carlo for simulating some systems and worse at others.

[^teller]: The 'Edward Teller' cited in the author list is
    [_that_](https://en.wikipedia.org/wiki/Edward_Teller) Edward Teller\.

[^volume-moves]: My code shows that volume moves have a few more moving parts
    than translational moves; Shell's course website and _Understanding
    Molecular Simulation_ both explain this topic quite well.

[^sequential]: Theoretically multiple threads could be helpful for parallelising
    the distance calculation, but there are other optimisations you'd make well
    before that point if I recall correctly.

[^ranges]: Uncertainties provided are standard errors as calculated by
    BenchmarkDotNet.

[^linalg]: The term "translation" may be borrowing from linear algebra here, in
    that the coordinates of the molecule are modified by a vector translation.

[^maybe-bug]: The `boxLength - naiveTranslation` in the segment below is
    probably a bug
