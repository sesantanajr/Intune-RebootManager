# Limitações conhecidas

English: [Known limitations](../../KNOWN_LIMITATIONS.md)

O que o produto não consegue fazer, por que, e o que você pode fazer a respeito. Leia antes de habilitar as reinicializações
automáticas. O que foi testado em cada sistema está no [VALIDATION.md](../../VALIDATION.md).

## Reinicialização

1. **Um aplicativo com trabalho não salvo pode segurar a reinicialização** quando `RestartBehavior` é Graceful ou Mandatory. O Windows
   mostra a própria tela, *Este aplicativo está impedindo a reinicialização*, e a pessoa pode cancelar ali. Mandatory tenta de novo
   depois de uma pausa, com nova contagem; Graceful não. Só *ForceAppsAfterCountdown* fecha os aplicativos de qualquer forma, e então o
   trabalho não salvo se perde ([modos de reinicialização](../../wiki/pt-BR/Modos-de-Reinicializacao.md)).
2. **Várias pessoas conectadas ao mesmo tempo não decidem juntas.** O *Reiniciar agora* avisa que há outras pessoas conectadas, mas
   quem confirma reinicia o computador para todas. A reinicialização automática também não espera por elas, a menos que você escolha
   *DeferWhileMultipleUsers*, como faz o perfil SharedDevices; ela então espera por até duas horas, no prazo absoluto só com
   `DeadlinePrecedence = 1`, que esse perfil define ([dispositivos compartilhados](../../wiki/pt-BR/Dispositivos-Compartilhados.md)).
3. **Reinicializações do Windows Update, do Intune e do Configuration Manager nunca são canceladas.** Elas podem vir antes do prazo do
   Reboot Manager. Uma reinicialização assim conta e começa um novo ciclo
   ([integração com o Windows Update](../../wiki/pt-BR/Integracao-com-Windows-Update.md)).
4. **Um ciclo por computador.** Prazo e adiamentos pertencem ao computador, não ao usuário.
5. **No Modern Standby, uma contagem pode terminar com a tela desligada.** Nesse tipo de suspensão, o Windows deixa os serviços
   trabalharem por instantes. A contagem só é mostrada de novo quando o serviço ficou parado por mais de dois minutos ou o Windows avisa
   que voltou da suspensão. Com o computador bloqueado a contagem espera, por no máximo `MaximumExceptionMinutes`, mas no prazo absoluto
   só com `DeadlinePrecedence = 1` ([exceções](../../wiki/pt-BR/Excecoes.md)).
6. **Um desligamento que outra pessoa ou programa agendou pode segurar a reinicialização automática por um dia.** O Windows recusa o
   serviço enquanto há outro desligamento agendado (erro 1190). O serviço espera até 24 horas por ele e depois toma o lugar dele. Com
   várias pessoas conectadas, o Windows só permite isso a uma reinicialização que fecha os aplicativos à força. Com Graceful e Mandatory,
   as reinicializações automáticas ficam então suspensas depois do número normal de tentativas, e os lembretes críticos continuam
   ([modos de reinicialização](../../wiki/pt-BR/Modos-de-Reinicializacao.md)).

## Lembretes

7. **O Não incomodar não pode ser detectado** por aplicativos de área de trabalho. O Windows coloca então a notificação em silêncio na
   central de notificações, e a janela não assume o lugar dela. A contagem final não é afetada: ela sempre usa a janela. Se os lembretes
   não podem passar despercebidos, use `ToastAndDialog` ou `DialogOnly` ([notificações](../../wiki/pt-BR/Notificacoes.md)).
8. **Reuniões são reconhecidas por um sinal, não com certeza**: um aplicativo conhecido (Teams, Zoom, Webex) está usando o microfone.
   Outros aplicativos e reuniões sem microfone não são reconhecidos. Nenhum conteúdo, título, som ou imagem é lido. Acrescente os seus
   aplicativos aos aplicativos críticos ([exceções](../../wiki/pt-BR/Excecoes.md)).

## Detecção

9. **A Inicialização Rápida é reconhecida por um evento que a Microsoft não documenta** (Kernel-Boot 27). Sem ele, essa partida não
   conta como reinicialização, e o ciclo continua ([detecção de boot](../../wiki/pt-BR/Deteccao-de-Boot-e-Fast-Startup.md)).
10. **A forma como o Windows foi encerrado vem do log do Sistema** (Kernel-Power 109 e 41, EventLog 6008). Quando esses registros faltam,
    usa-se o texto do evento 1074, em inglês, português, espanhol, alemão, francês, italiano e holandês. Uma causa desconhecida ainda
    conta como reinicialização, porque o Windows realmente iniciou de novo.
11. **Uma reinicialização pendente do Windows é reconhecida em parte por convenção.** A função do Windows Update é oficial; as chaves de
    registro `RebootRequired` e `RebootPending` são muito usadas, mas não documentadas. `PendingFileRenameOperations` só vai para o log.

## Implantação

12. **O Intune aceita só os textos em inglês das políticas.** Os textos em português funcionam com a Política de Grupo. Os lembretes dos
    usuários não são afetados: eles seguem a política `Language` ou o idioma do Windows.
13. **A importação de arquivos ADMX no Intune é um recurso em prévia** da Microsoft. Um arquivo cujo namespace o tenant já tem é
    recusado; por isso o namespace deste ADMX muda a cada versão principal. Só uma importação prova que um tenant aceita o arquivo
    ([importação de ADMX](../../wiki/pt-BR/Intune-Importacao-ADMX.md)).
14. **Os programas e scripts não são assinados.** Uma política de execução *AllSigned* definida por Política de Grupo ou Intune, o App
    Control for Business, o AppLocker e a regra do Defender *Block executable files from running unless they meet a prevalence, age, or
    trusted list criterion* podem bloqueá-los. Assine o pacote com o seu certificado
    ([como fazer](../../wiki/pt-BR/Compilando-o-Codigo.md#a-sua-assinatura)) ou libere os arquivos por hash. Onde o App Control ou o
    AppLocker só restringe o PowerShell, os scripts de detecção, de saúde e de conformidade funcionam sem assinatura; o instalador avisa
    que não consegue trabalhar ali e não muda nada.
15. **ARM64 exige o Windows 11.** O instalador recusa o Windows 10 em ARM64 (código de saída 1633).
16. **O Windows Server não é um alvo**, embora os testes automáticos rodem nele. O Windows de 32 bits e o Windows 10 anterior à versão
    1809 não têm suporte ([requisitos](../../wiki/pt-BR/Requisitos.md)).

## Segurança e relatórios

17. **Um administrador local pode desligá-lo.** Ele pode parar ou remover o serviço e alterar seus valores. O produto não se esconde nem
    se defende; as Correções e a conformidade personalizada mostram a falha ([modelo de segurança](../../wiki/pt-BR/Modelo-de-Seguranca.md)).
18. **Sem telemetria e sem painel próprio.** Os relatórios vêm do Intune (Correções, conformidade personalizada) ou do status, dos logs e
    dos eventos de cada computador ([status e relatórios](../../wiki/pt-BR/Status-e-Relatorios.md)).

## Não é erro, mas sempre perguntam

* Uma reinicialização que o usuário escolheu ou agendou não é segurada por exceções, janelas de manutenção ou horário ativo.
* As exceções têm um limite por ciclo, então não conseguem adiar uma reinicialização para sempre.
* Uma política inválida suspende as reinicializações automáticas, mesmo que a última política válida permitisse uma.
* As Correções e a conformidade personalizada nunca reiniciam um computador.

Falta algo aqui? Abra uma [issue](https://github.com/sesantanajr/Intune-RebootManager/issues) com a compilação do Windows, o que você viu
e as linhas do log. Problemas de segurança vão pelo [formulário privado](../../SECURITY.md#segurança-pt-br).
