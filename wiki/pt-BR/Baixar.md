# Baixar

English: [Download](Download)

**Versão 2.0.0** para Windows 10 (versão 1809 ou posterior) e Windows 11 em x64, e Windows 11 em ARM64. Nada mais precisa ser instalado nos dispositivos ([Requisitos](Requisitos)).

| Arquivo | Tamanho | O que é |
|---|---|---|
| **[Intune-RebootManager-2.0.0.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0.intunewin)** | 1 MB | O app Win32 para o Intune. Um só arquivo para x64 e ARM64 |
| **[Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip)** | menos de 0,1 MB | Todo o resto para o Intune: ADMX e ADML, script de detecção, correções, conformidade personalizada |
| [Intune-RebootManager-2.0.0-Package.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Package.zip) | 1 MB | O mesmo aplicativo em arquivos comuns |
| [SHA256SUMS.txt](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/SHA256SUMS.txt) | | Somas de verificação dos três arquivos |

[Página da release](https://github.com/sesantanajr/Intune-RebootManager/releases/tag/v2.0.0) · [Todas as versões](https://github.com/sesantanajr/Intune-RebootManager/releases) · [Novidades](Novidades)

## De quais arquivos eu preciso?

| Você quer | Baixe | Depois leia |
|---|---|---|
| Implantar com o Intune | O `.intunewin` e o `Intune-files.zip` | [Implantação no Intune passo a passo](Implantacao-no-Intune-Passo-a-Passo) |
| Configurar por Política de Grupo | `Intune-files.zip` (pasta `ADMX`) | [Implantação via Política de Grupo](Implantacao-via-Group-Policy) |
| Implantar com o Configuration Manager ou outra ferramenta | `Package.zip` | [Referência dos scripts](Referencia-dos-Scripts) |
| Experimentar em um computador | `Package.zip` e depois `Install.ps1` como administrador | [Testes e simulação](Testes-e-Simulacao) |
| Atualizar da versão 1.0 | O `.intunewin` e o `Intune-files.zip` | [Novidades](Novidades), [Atualização e desinstalação](Atualizacao-e-Desinstalacao) |
| Compilar e assinar por conta própria | O código-fonte | [Compilando o código](Compilando-o-Codigo) |

## O que há dentro

```text
Intune-RebootManager-2.0.0-Intune-files.zip
  ADMX\            Intune-RebootManager.admx, en-US\ e pt-BR\ (ADML)
  Win32-app\       Detect.ps1, o script de detecção do app Win32
  Remediations\    Dois pares de scripts: saúde e tempo sem reiniciar
  Compliance\      Script e regras da conformidade personalizada
  README.txt       Para onde vai cada arquivo

Intune-RebootManager-2.0.0-Package.zip
  Install.ps1, Uninstall.ps1, Repair.ps1
  bin\             Serviço, janela de lembrete, ferramenta de diagnóstico
  Scripts\         Ferramentas de suporte
  manifest.json    SHA-256 de cada arquivo; o Install.ps1 confere
```

## Conferir o download

```powershell
Get-FileHash .\Intune-RebootManager-2.0.0.intunewin -Algorithm SHA256   # compare com o SHA256SUMS.txt
gh attestation verify .\Intune-RebootManager-2.0.0.intunewin --repo sesantanajr/Intune-RebootManager
```

A soma de verificação prova que o arquivo chegou inteiro. A atestação prova de onde ele vem: que foi gerado pelo workflow de publicação deste repositório, e a partir de qual commit. Ela exige a [GitHub CLI](https://cli.github.com).

O Windows marca arquivos vindos da internet. Se quiser iniciar os scripts do `Package.zip` manualmente, desbloqueie o zip antes de extrair:

```powershell
Unblock-File .\Intune-RebootManager-2.0.0-Package.zip
```

Os programas e scripts não têm assinatura de código. Organizações que só permitem código assinado podem [compilar e assinar](Compilando-o-Codigo) o pacote com o próprio certificado.

## Versões anteriores

A versão 1.0.0 continua na página [Releases](https://github.com/sesantanajr/Intune-RebootManager/releases/tag/v1.0.0) como referência. Não a use em implantações novas: ela não consegue reiniciar um computador com usuário conectado, a menos que os aplicativos sejam fechados à força.
