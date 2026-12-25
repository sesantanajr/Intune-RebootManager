# Security

Português (Brasil): [ver abaixo](#segurança-pt-br).

## Reporting a vulnerability

Report it privately through
[GitHub Security Advisories](https://github.com/sesantanajr/Intune-RebootManager/security/advisories/new). Do not open a public issue.
Include the version, the build of Windows, the steps and the impact. You will receive an answer within 7 days.

Supported version: the latest release.

## In short

* Only the owner of the policy (administrator of Intune or Group Policy) can make the product restart a computer by itself.
* The service gives nobody more rights: its commands accept no paths, command lines or scripts, and it never downloads code.
* An invalid policy never restarts a computer. Without a policy the product only observes.
* It is **not** tamper-proof against local administrators, and it does not pretend to be.
* The files of a release are built from a tag by GitHub Actions and have an attestation of origin. They are not code-signed.

Boundaries, threats, limits and a checklist for administrators: **[Security model](docs/en-US/SECURITY-MODEL.md)**.

## Segurança (pt-BR)

### Relatar uma vulnerabilidade

Relate de forma privada pelo
[GitHub Security Advisories](https://github.com/sesantanajr/Intune-RebootManager/security/advisories/new). Não abra uma issue pública.
Informe a versão, a compilação do Windows, os passos e o impacto. Você recebe uma resposta em até 7 dias.

Versão com suporte: a mais recente.

### Em resumo

* Só o dono da política (administrador do Intune ou da Política de Grupo) pode fazer o produto reiniciar um computador sozinho.
* O serviço não dá mais direitos a ninguém: seus comandos não aceitam caminhos, linhas de comando ou scripts, e ele nunca baixa código.
* Uma política inválida nunca reinicia um computador. Sem política, o produto só observa.
* Ele **não** é inviolável para administradores locais, e não finge ser.
* Os arquivos de uma versão são gerados a partir de uma tag pelo GitHub Actions e têm atestado de origem. Eles não têm assinatura de código.

Fronteiras, ameaças, limites e uma lista para administradores: **[Modelo de segurança](docs/pt-BR/MODELO-DE-SEGURANCA.md)**.
