# Hegemonia Mundial

Hegemonia Mundial é um jogo de estratégia em tempo real com foco geopolítico e militar. O projeto reúne gestão nacional e econômica, diplomacia, construção de infraestrutura e comando de forças terrestres, navais e aéreas em um mapa global.

## Estado do projeto

Projeto em desenvolvimento, feito na Unity. O repositório contém o projeto-fonte; uma build deve ser gerada e validada separadamente no Editor antes de ser distribuída.

## Requisitos

- Unity Editor `6000.2.15f1`
- Unity Hub para instalar a versão do Editor e abrir o projeto

## Como abrir

Clone o repositório:

```bash
git clone https://github.com/erickmfc/Hegemonia-Mundial.git
```

No Unity Hub, escolha **Add project from disk** e selecione a pasta clonada. Abra o projeto com Unity `6000.2.15f1`.

## Cenas principais

As cenas atualmente configuradas em Build Settings são:

- `Assets/Scenes/Menu cena.unity` — menu inicial.
- `Assets/Scenes/GlobalMapRTS.unity` — mapa principal da partida.

## Build para Windows

O projeto inclui a opção **Hegemonia > Build > Compatibility Windows 64 (D3D11)** no Editor. Gere e valide a build no ambiente Unity antes de distribuir o executável.

## Documentação

- [Documentação do projeto](DOCUMENTACAO_PROJETO.md)
- [Sistema de navegação naval](README_NAVEGACAO_NAVAL.md)
