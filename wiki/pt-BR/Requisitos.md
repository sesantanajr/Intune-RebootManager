# Requisitos

English: [Requirements](Requirements)

O que os computadores precisam ter, o que o Intune ou a Política de Grupo precisa e o que você precisa se gerar o pacote por conta própria. O instalador confere os requisitos do computador e diz o que falta.

## Computadores

| Requisito | Detalhe |
|---|---|
| Windows em x64 | Windows 10 versão 1809 (compilação 17763) ou posterior, inclusive LTSC 2019 e LTSC 2021, e Windows 11 |
| Windows em ARM64 | Windows 11. O Windows 10 em ARM não executa programas .NET Framework de 64 bits |
| .NET Framework | 4.7.2 ou posterior. Faz parte das versões do Windows acima: 4.7.2 na versão 1809, 4.8 ou 4.8.1 nas seguintes |
| Disco | 50 MB livres para a instalação; os programas usam 2 MB |
| PowerShell | Windows PowerShell 5.1, parte do Windows. Sem PowerShell 7 e sem módulos |
| Conta | O serviço roda como LocalSystem. Os lembretes rodam com os direitos do usuário conectado, nunca elevados |
| Rede | Nenhuma. Não há telemetria; só imagens de identidade visual em um servidor precisam de acesso a ele ([Privacidade](Privacidade)) |

Sem suporte: Windows de 32 bits e Windows 10 anterior à versão 1809. O Windows Server não é um alvo do produto. Os testes automáticos também rodam no Windows Server 2022 e 2025, mas lembretes em um servidor só fazem sentido em casos especiais ([Limitações conhecidas](Limitacoes-Conhecidas)).

O que foi testado em cada sistema está no [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md).

## Gerenciamento

| Para usar | Você precisa de |
|---|---|
| O app Win32 | Intune, e Windows Pro, Enterprise ou Education ([Intune: app Win32](Intune-App-Win32)) |
| As políticas no Intune | A importação de arquivos ADMX, um recurso em prévia que só aceita textos em inglês ([Intune: importação de ADMX](Intune-Importacao-ADMX)) |
| As políticas por Política de Grupo | Active Directory, e os arquivos ADMX e ADML no Central Store ([Implantação via Política de Grupo](Implantacao-via-Group-Policy)) |
| Correções (opcional) | Windows Enterprise E3/E5, Education A3/A5 ou Windows VDA. É um requisito da Microsoft ([Intune: Correções](Intune-Correcoes)) |
| Conformidade personalizada (opcional) | Nada mais ([Intune: Conformidade personalizada](Intune-Conformidade-Personalizada)) |
| Outra ferramenta de distribuição | Ela precisa executar o `Install.ps1` como SYSTEM ou administrador ([Referência dos scripts](Referencia-dos-Scripts)) |

## Direitos

* Instalar, remover, reparar, redefinir e exportar diagnósticos exigem um administrador ou SYSTEM.
* `status`, `Get-Status.ps1`, `Get-Configuration.ps1`, `Test-Configuration.ps1`, `simulate` e `preview` funcionam para qualquer usuário.
* `reevaluate` exige um administrador ou SYSTEM ([CLI de diagnóstico](CLI-de-Diagnostico)).

## Gerar o pacote por conta própria

Só é necessário para a sua própria assinatura, as suas imagens no pacote ou as suas alterações: Windows, o .NET SDK 10 e, para as políticas, Python 3.10 ou posterior ([Compilando o código](Compilando-o-Codigo)). A release está pronta para uso ([Baixar](Baixar)).

## Antes de implantar

1. Leia as [limitações conhecidas](Limitacoes-Conhecidas).
2. Planeje as etapas: observar, lembrar, reiniciar ([Estratégia de implantação](Estrategia-de-Implantacao)).
3. Prepare nomes, cores e imagens, se quiser os seus ([Identidade visual](Identidade-Visual)).
