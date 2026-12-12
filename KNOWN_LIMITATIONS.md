# Known limitations

Português (Brasil): [ver abaixo](#limitações-conhecidas-pt-br).

1. **Not tamper-proof for local administrators.** A local administrator can stop or delete the service, change the registry
   or the files. The product reports this through Remediations and Custom Compliance; it does not try to hide or protect itself
   (no hiding, no self-healing outside the documented components).
2. **Intune ADMX import accepts only the en-US ADML.** The Portuguese (Brazil) ADML works with Group Policy (Central Store or
   local `PolicyDefinitions`). In Intune the settings appear in English; the end-user interface is still localized by the
   `Language` policy or the user's display language.
3. **Intune ADMX import is a preview feature.** Re-uploading the same namespace fails while it is in use: delete the old file or
   use a new namespace version. XML validation in CI does not prove that a given tenant accepts the file.
4. **Fast Startup detection depends on Kernel-Boot event 27**, which is not officially documented. When the event is missing or
   unreadable, a Fast Startup boot is not recognized as a restart, which is the conservative outcome (the cycle continues).
5. **Shutdown type comes from event 1074 text**, which is localized. A word list covers English, Portuguese, Spanish, German,
   French, Italian and Dutch. An unknown cause is accepted as a full boot (a new kernel session really started).
6. **Meeting detection is a heuristic**: a known meeting app (Teams, Zoom, Webex) currently using the microphone. Other apps or a
   meeting without microphone use are not detected. No content, title, audio or video is read.
7. **Focus assist / Do not disturb is not detectable** by desktop apps. Toasts are then delivered silently to the notification
   center; with the default `ToastWithDialogFallback` mode the dialog is not shown in that case because Windows reports the toast
   as delivered.
8. **Toasts need an AppUserModelID.** The service creates a Start menu shortcut and the agent registers the ID under HKCU. If
   both fail, the toast fails and the dialog fallback is used. Elevated processes cannot show toasts (the agent is never elevated).
9. **Pending restart detection relies partly on registry conventions.** `Microsoft.Update.SystemInfo.RebootRequired` is the
   official API. The Windows Update `RebootRequired` key and the Component Based Servicing `RebootPending` key are widely used
   conventions, not documented contracts, and they also count as a pending restart. `PendingFileRenameOperations` is only logged
   as a heuristic and never decides anything.
10. **Windows Update, Intune and Configuration Manager restarts are never cancelled.** They may restart the device before the
    Reboot Manager deadline; that restart counts as a valid boot.
11. **One cycle per device.** On shared devices every signed-in user sees the same cycle (or only the console user, by policy).
12. **No telemetry and no central dashboard.** Reporting is local (registry status, logs, Event Log) and through Intune
    Remediations and Custom Compliance.
13. **Self-contained publish size**: the 1.0.0 win-x64 package measured 183 MB (318 files; 78 MB as a zip) because the .NET
    and WPF runtimes are included.
14. **ARM64** builds are produced by the release workflow but have not been tested on ARM64 hardware (see VALIDATION.md).
15. **Windows Server and Windows 10 LTSC 2019 or older** are not tested. Supported target: Windows 10 22H2 and Windows 11.

## Limitações conhecidas (pt-BR)

1. **Não é inviolável para administradores locais.** Um administrador local pode parar ou excluir o serviço e alterar o registro
   ou os arquivos. O produto informa isso via Remediations e Custom Compliance; não tenta se ocultar nem se proteger.
2. **A importação de ADMX do Intune aceita só o ADML en-US.** O ADML pt-BR funciona com Group Policy (Central Store ou
   `PolicyDefinitions` local). No Intune as configurações aparecem em inglês; a interface do usuário continua localizada pela
   política `Language` ou pelo idioma do Windows.
3. **A importação de ADMX do Intune está em preview.** Reenviar o mesmo namespace falha enquanto estiver em uso. A validação XML do
   CI não prova que um tenant aceita o arquivo.
4. **A detecção do Fast Startup depende do evento 27 do Kernel-Boot**, não documentado oficialmente. Sem o evento, um boot com
   Fast Startup não conta como reinicialização (resultado conservador).
5. **O tipo de desligamento vem do texto do evento 1074**, que é localizado. Causa desconhecida é aceita como boot completo.
6. **A detecção de reunião é heurística** (app de reunião conhecido usando o microfone). Nenhum conteúdo é lido.
7. **O Assistente de foco / Não incomodar não é detectável.** O toast vai silenciosamente para a central de notificações.
8. **Toasts precisam de AppUserModelID** (atalho no menu Iniciar + registro em HKCU). Se falhar, o diálogo é usado.
9. **A detecção de reinicialização pendente depende em parte de convenções do registro.** Só `RebootRequired` da API do Windows
   Update é oficial; as chaves `RebootRequired` (Windows Update) e `RebootPending` (Component Based Servicing) são convenções e
   também contam; `PendingFileRenameOperations` é apenas registrado como heurística.
10. **Reinicializações do Windows Update, Intune e Configuration Manager nunca são canceladas.**
11. **Um ciclo por dispositivo.**
12. **Sem telemetria e sem painel central.**
13. **Tamanho do pacote self-contained**: o win-x64 da 1.0.0 mediu 183 MB (318 arquivos; 78 MB compactado).
14. **ARM64** não foi testado em hardware ARM64.
15. **Windows Server e LTSC 2019 ou anterior** não são testados. Alvo: Windows 10 22H2 e Windows 11.
