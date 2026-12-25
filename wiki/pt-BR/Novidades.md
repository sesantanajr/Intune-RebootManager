# Novidades da versão 2.0

English: [What is new](What-Is-New)

A versão 2.0.0 é a maior atualização até agora. O serviço, a janela, as políticas, o instalador e os scripts do Intune foram revisados e corrigidos, e reescritos onde era preciso. A versão 2.0 lê todos os valores de política da 1.0 e acrescenta um; algumas regras do prazo, do aviso e dos lembretes foram corrigidas. A lista completa está no [changelog](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md) (em inglês). **[Baixar](Baixar)**

## Leia antes de atualizar

**As reinicializações automáticas agora acontecem de verdade.** A versão 1.0 pedia a reinicialização de um jeito que o Windows recusa enquanto há um usuário conectado (erro 1191). Só funcionava `RestartBehavior = 2`, que fecha os aplicativos à força. Se você usa reinicialização automática (`ManagementMode = 2`, `MandatoryRestart = 1`, `AuditMode = 0`), os computadores acima do limite reiniciam depois da atualização. Onde a versão 1.0 tentou sem sucesso, os lembretes recomeçam com o aviso mínimo da sua política (`MinimumNoticeHours`, 4 horas por padrão). A contagem visível é a última parte dele, e então o computador reinicia.

Por isso, avise os usuários antes, ou use `ManagementMode = 1` (somente notificar) nos primeiros dias e veja nos relatórios quantos dispositivos estão vencidos ([Estratégia de implantação](Estrategia-de-Implantacao)).

## Em números

| | Versão 1.0 | Versão 2.0 |
|---|---|---|
| Tamanho instalado | 182 MB, 309 arquivos | 2 MB, 17 arquivos de programa |
| Download para o Intune | 78 MB (x64) ou 74 MB (ARM64) | 1 MB para x64 e ARM64 |
| Runtime | Uma cópia do .NET 10 em cada pacote | .NET Framework, parte do Windows e atualizado pelo Windows Update |
| Janela de lembrete na tela (um computador, três aberturas) | 0,8 a 2,2 s | 0,4 a 0,8 s |
| Políticas | 101 | 102 |
| Atualização que falha | O serviço podia ficar parado | A versão anterior volta e funciona |

O motivo de usar C# sobre o .NET Framework, e não Rust ou um .NET mais novo, está no [ADR 0001](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0001-runtime.md) (com resumo em português).

## Para quem usa o computador

* Os lembretes chegam: na versão 1.0, a primeira notificação de um usuário nunca era enviada.
* O lembrete aparece na frente sem tirar o teclado do aplicativo em uso.
* O horário na tela é o da reinicialização, também depois do último adiamento.
* Uma reinicialização agendada pode ser cancelada até começar.
* Depois da reinicialização, o Windows reabre os aplicativos que permitem isso.
* Se uma contagem não pôde ser vista, por exemplo porque o computador estava suspenso, ela aparece de novo, normalmente por pelo menos cinco minutos.
* Se uma reinicialização, um adiamento ou um agendamento não for possível, a janela diz por quê.
* Se outro software bloquear o programa de lembretes, o próprio Windows diz a que horas o computador reinicia.

## Para administradores

* **Um só pacote** para x64 e ARM64, com 1 MB.
* **Um instalador que funciona como uma transação**: confere antes, troca os arquivos, espera o serviço responder e volta atrás se algo falhar ou se ele for interrompido. Ele devolve códigos que o Intune entende e nunca troca uma versão mais nova por acidente ([Atualização e desinstalação](Atualizacao-e-Desinstalacao)).
* **Configurações > Aplicativos** lista o produto.
* **Respostas melhores**: o `status` diz em palavras se este computador será reiniciado automaticamente e, se não, qual configuração impede. O log do serviço diz o que segura uma reinicialização devida, quem a pediu ao Windows, como, e o que o Windows respondeu ([CLI de diagnóstico](CLI-de-Diagnostico), [Registros de log](Registros-de-Log)).
* **Correções que perguntam ao próprio serviço** se ele funciona, e o reparam quando ele não responde ([Intune: Correções](Intune-Correcoes)).
* **Uma política só vale quando está completa**: uma alterada é usada depois de ficar dez segundos sem mudar, e encerra uma contagem em andamento quando dá mais tempo ([Prazos e contagem final](Prazos-e-Contagem-Final#quando-a-política-muda-durante-a-contagem)).
* **Arquivos que você pode conferir**: somas de verificação e atestação de origem em cada release ([Baixar](Baixar)).

## Políticas

* Nova: *Reabrir aplicativos após a reinicialização* (`ReopenAppsAfterRestart`), ligada por padrão.
* O ADMX tem um namespace com versão (`Jornada365.Policies.RebootManager.V2`) e a categoria *Intune Reboot Manager 2*. Você pode importá-lo no Intune ao lado do antigo e migrar no seu ritmo.
* *Configurar o Prazo da Reinicialização* agora se chama *Configurar o Aviso Mínimo*, que é o que essa política sempre definiu (`MinimumNoticeHours`). O prazo em si é *Configurar o Uptime Máximo*.
* Os textos de ajuda foram comparados com o código e corrigidos nos dois idiomas.

**Você não precisa mudar nada**: a versão 2.0 lê todos os valores da versão 1.0. Como passar para os modelos novos: [Intune: importação de ADMX](Intune-Importacao-ADMX#vindo-da-versão-10).

## Requisitos que mudaram

* Windows 10 a partir da versão 1809 (também LTSC 2019), ou Windows 11, em x64. ARM64 exige Windows 11.
* .NET Framework 4.7.2 ou posterior, que essas versões do Windows já trazem ([Requisitos](Requisitos)).

## Como atualizar

No Intune, adicione a versão 2.0.0 como um novo app Win32 que substitui a 1.0.0 com *Uninstall previous version* = **No**. O ciclo, os adiamentos já usados, os logs e a política são mantidos; os adiamentos só recomeçam onde reinicializações automáticas da versão 1.0 falharam. Passo a passo: [Atualização e desinstalação](Atualizacao-e-Desinstalacao).
