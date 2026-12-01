# Instruções obrigatórias para agentes — Hegemonia Mundial

Antes de fazer qualquer análise de implementação ou edição neste projeto, leia integralmente:

`REGRAS_FIXAS_ARQUITETURA.md`

Essas regras são obrigatórias e fazem parte do contrato de manutenção do jogo. O agente deve preservar todas as funcionalidades existentes, incluindo UI, menus, HUDs, cenas, prefabs, sistemas e integrações. Não deve remover, substituir, reorganizar ou “simplificar” nada fora do pedido atual. Em caso de dúvida, deve preservar o comportamento atual.

## Ritual de entrada obrigatório

Na primeira resposta de cada tarefa, depois de ler as regras, o agente deve apresentar um plano resumido com objetivo, arquivos a consultar, arquivos a alterar/criar, riscos e verificações. Nenhuma edição deve ser feita antes desse plano. Se a execução precisar sair do plano, o agente deve atualizar o plano e explicar a razão antes de continuar.

Use este bloco no início de qualquer prompt enviado a outro agente:

> Preserve todas as funcionalidades existentes, não remova UI, menus ou HUDs, não exclua nada que não esteja explicitamente nesta tarefa. Em caso de dúvida, preserve o comportamento atual. Leia e siga integralmente `REGRAS_FIXAS_ARQUITETURA.md` e apresente um plano resumido de arquivos antes de editar.

Se o agente não puder cumprir este procedimento, ele deve parar antes de editar e informar a limitação.


## Projeto original como unico local de trabalho no PC

- Para tarefas do Hegemonia neste PC, use somente o projeto Unity original em `D:\Hegemonia-Mundial`. Antes de editar ou testar, confirme o caminho do projeto. Se o chat estiver em outro local, nao altere essa copia; volte ao original ou informe que ele nao esta acessivel.
- Nao crie, baixe ou extraia novas copias do projeto em C: nem em D:, inclusive em Downloads, Temp, caches de QA ou diretorios de trabalho alternativos. Nao use novo clone, Git worktree, ZIP extraido ou copia de Assets/Library como atalho para implementar ou testar. Nao abra uma segunda instancia do Unity para validar uma copia.
- Integre alteracoes pontuais no original, conferindo o diff e preservando trabalho local, cenas abertas e saves. Para testes, use checks direcionados do original quando for seguro. Se uma partida, os saves, outro trabalho ou falta de espaco impedirem a validacao, informe o limite em vez de duplicar o projeto.
- Esta regra nao autoriza apagar copias e backups que ja existam.
