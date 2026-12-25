# 1. Stay in C# and run on the .NET Framework that is part of Windows

* Status: accepted, 2026-12-24, for version 2.0.0
* Replaces the choice of version 1.0.0 (C# on .NET 10, self-contained)

Resumo em português no [fim da página](#resumo-pt-br).

## Context

Version 1.0.0 shipped the whole .NET 10 runtime with the product: one package per processor architecture, about 183 MB each, to
show a reminder and to restart a computer. Before the largest update so far, the question was whether to rewrite the product in
Rust, or to keep the code and change what it runs on.

The product has three parts: a LocalSystem service, an agent with a window and notifications in the session of the user, and a
command-line tool. About 9,000 lines of C# without the generated files, most of them the restart cycle and its rules.

## Options

| Option | Package | On the device | Verdict |
|---|---|---|---|
| A. .NET 10, self-contained (as in 1.0.0) | 183 MB for each architecture | Nothing to install. A security update of .NET needs a new package of this product | Works, but heavy, and the runtime is only as current as the last package |
| B. .NET 10, installed separately | Small | The .NET Desktop Runtime has to be deployed and updated on every device | Adds a dependency that breaks the product when it is missing |
| **C. .NET Framework 4.7.2 or later** | **2 MB, one package for x64 and ARM64** | **Part of Windows, updated by Windows Update** | **Chosen** |
| D. C# compiled to native code (Native AOT) | Small | Nothing to install | WPF, the technology of the window, does not support it |
| E. Rewrite in Rust | Expected to be small | Nothing to install | See below |

## What was measured

Options A and C were built from the same code and compared on one computer (Windows 11, x64):

| | A. .NET 10, self-contained | C. .NET Framework |
|---|---|---|
| Files, size | 309 files, 182 MB | 17 files, 2 MB |
| Reminder window on the screen, three starts in a row | 2222, 1005 and 822 ms | 764, 419 and 506 ms |
| Memory of the window (working set) | 131 to 148 MB | 102 MB |
| Memory of the window (private) | 76 to 82 MB | about 90 MB |
| Picture of the window | reference | identical, byte by byte |

Rust was **not** measured. A native program would very probably use less memory than WPF; its size would be similar to option C.

## Decision

Option C.

## Why not Rust

* **The defects were not of the kind that a language prevents.** The analysis of version 1.0.0 found a restart call that Windows
  refuses while somebody is signed in, boots recognized by translated texts, a service path without quotes, a data folder that
  another user could own, an update that could not be undone. All of them are wrong assumptions about Windows. They would have
  been carried over to the new code, or found again there.
* **The advantage that matters is already there.** The package went from 183 MB to 2 MB without a rewrite.
* **The window would have to be built again**, with everything that WPF provides: screen readers, keyboard, high contrast, text
  scaling, several monitors. For a program that interrupts people, accessibility is not a place to start from zero.
* **The restart cycle would have to be proven again.** It is covered by more than 300 tests that run against this code.
* **The people who maintain it.** Administrators of Windows and Intune read C# and PowerShell more often than Rust.

## Consequences

Good:

* One small package for x64 and ARM64. The runtime is patched by Windows Update, without a new package of this product.
* No file of the runtime in the installation folder, and nothing to extract at the first start.

Bad, and accepted:

* The .NET Framework receives fixes but no new features, and Microsoft recommends the modern .NET for *new* development. It is a
  component of Windows and follows the support of the version of Windows it is part of. Current sources are in
  [REFERENCES.md](../REFERENCES.md).
* New language features need small helper types at build time (PolySharp), and a few libraries that are part of the modern .NET
  are in the package (System.Text.Json and what it needs).
* Windows 10 for ARM has no native .NET Framework for ARM64 programs. ARM64 is supported on Windows 11 only.

## When to look at this again

* Microsoft announces a date for the removal of the .NET Framework from Windows.
* The memory of the agent becomes a problem on real devices. It runs only while there is something to show.
* The window has to be rebuilt for another reason.

## Resumo (pt-BR)

A versão 2.0 continua em C#, mas deixa de levar o .NET 10 dentro do pacote: ela usa o .NET Framework 4.7.2 ou posterior, que já
faz parte do Windows e é atualizado pelo Windows Update. O pacote caiu de 183 MB (um por arquitetura) para 2 MB (um só, para x64
e ARM64), e a janela abre em menos da metade do tempo no computador em que foi medida.

A reescrita em Rust foi avaliada e recusada: os defeitos encontrados na 1.0 eram suposições erradas sobre o Windows, que nenhuma
linguagem evita; o ganho de tamanho já veio sem reescrever; e a janela acessível e o ciclo, coberto por mais de 300 testes,
teriam de ser refeitos e provados de novo. O consumo de memória em Rust não foi medido: provavelmente seria menor que o do WPF.
