#!/usr/bin/env bash
# Generates the wiki pages "Intune deployment step by step" (EN and pt-BR) from docs/<lang>/ guides.
# Wiki pages cannot use repository-relative paths: images point to raw.githubusercontent.com (main) and wiki links lose ../../wiki/<lang>/.
set -euo pipefail
cd "$(dirname "$0")/.."
R='https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/'
sed -e "s#\.\./images/intune/#$R#g" -e 's#(\.\./\.\./wiki/en-US/\([A-Za-z0-9-]*\)\.md)#(\1)#g' \
    -e 's#^Português (Brasil): \[Guia de implantação\](\.\./pt-BR/GUIA-DE-IMPLANTACAO\.md)#Português (Brasil): [Implantação no Intune passo a passo](Implantacao-no-Intune-Passo-a-Passo)#' \
    -e 's#^\# Deployment guide: Microsoft Intune, step by step#\# Intune deployment step by step#' \
    docs/en-US/DEPLOYMENT-GUIDE.md > wiki/en-US/Intune-Deployment-Step-by-Step.md
sed -e "s#\.\./images/intune/#$R#g" -e 's#(\.\./\.\./wiki/pt-BR/\([A-Za-z0-9-]*\)\.md)#(\1)#g' \
    -e 's#^English: \[Deployment guide\](\.\./en-US/DEPLOYMENT-GUIDE\.md)#English: [Intune deployment step by step](Intune-Deployment-Step-by-Step)#' \
    -e 's#^\# Guia de implantação: Microsoft Intune, passo a passo#\# Implantação no Intune passo a passo#' \
    docs/pt-BR/GUIA-DE-IMPLANTACAO.md > wiki/pt-BR/Implantacao-no-Intune-Passo-a-Passo.md
echo "Wiki guide pages generated."
