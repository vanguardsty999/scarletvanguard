# Roadmap técnico — Scarlet Vanguard

Este roadmap descreve o trabalho de compatibilidade de forma verificável. O
objetivo é melhorar o runtime e o launcher para títulos que o usuário esteja
autorizado a testar; não inclui modificar executáveis, conteúdo ou mecanismos
de proteção do jogo.

## Estado em 2 de dezembro de 2026

- O caminho NVIDIA local chegou a apresentar cena 3D, iluminação, água e HUD.
- O desempenho ainda é insuficiente em gameplay: observações recentes variam
  aproximadamente entre 7 e 16 FPS, com milhares de draws por frame.
- O GPU da RTX 3070 estava saturado, enquanto VRAM não estava esgotada. Isso
  aponta para custo de tradução/submissão e shaders, não para um simples teto
  de FPS nem para falta de RAM.
- Há um título que solicita 1.245.184 descritores contra uma janela física de
  1.000.000. O remapeamento lógico→físico existe como perfil experimental e
  ainda precisa de aceite visual e captura GPU.
- Há compute shaders que o tradutor ainda recusa: semântica de lanes/waves,
  proveniência de endereço/descritor, uma forma de LDS e uma escrita parcial
  de UAV. Eles devem continuar explícitos nos logs; não serão transformados em
  no-op silencioso.

## P0 — correção e reprodutibilidade

1. **Toolchain do runtime**
   - Instalar/configurar uma toolchain MinGW compatível com
     `x86_64-pc-windows-gnullvm` e validar `cargo check`/testes do runtime.
   - Critério: build isolado, hashes registrados e nenhum binário de teste
     substitui `bin/VanguardScarletX.exe` sem teste de cena.

2. **Descriptor window**
   - Rodar o perfil `NVIDIA Janela de Descritores` em namespace de cache novo.
   - Capturar PIX de um frame em cena que use índices acima de 1.000.000.
   - Critério: sem descriptor nulo por overflow, sem device removal e sem
     regressão da cena comparado ao perfil NVIDIA estável.

3. **Fluxo do launcher**
   - Manter perfil salvo, pasta do jogo e caminho do runtime independentes de
     projetos externos.
   - Critério: abrir/fechar launcher não modifica arquivos do jogo; o botão
     Iniciar inicia apenas o runtime empacotado selecionado.

4. **Higiene de distribuição**
   - Manter `bin/` com um único runtime/launcher ativo e um único diretório de
     rollback; ignorar `bin/`, `obj/`, caches e árvores de comparação locais.
   - Critério: uma clonagem limpa não contém jogo, cache, dump, build intermediário
     ou cópia de upstream não consolidada.

## P1 — custo por frame

1. **Frame capture antes de tuning**
   - Capturar PIX/ETW em uma cena aquecida e outra fria.
   - Separar tempo de GPU, waits de fila, upload, criação de PSO e CPU de
     gravação de command lists.

2. **PSO e indiretos**
   - Confirmar hit rate de cache e contar pipelines compiladas no frame.
   - Medir batching de indirect draws sem mudar semântica de sincronização.
   - Critério: redução mensurável de p95, sem aumentar draws descartados.

3. **Streaming e cópias**
   - Validar a cópia larga (`VICTORY_COPY_WIDE=1`) com igualdade de páginas e
     bytes transferidos em teste unitário.
   - Medir reuploads, pressão de host e textura residente. Ajustar somente se
     as métricas mostrarem gargalo de cópia/streaming.

## P2 — tradução de compute

Ordem de implementação, sempre com shader capturado e teste de regressão:

1. escrita parcial de imagem/UAV;
2. endereçamento LDS observado;
3. reconstrução de endereços root/SRV e proveniência de descritor;
4. máscaras de lane e semântica wave.

Critério para cada item: o shader deixa de ser descartado, produz saída
verificada e não altera resultados de shaders já suportados.

## Fora de escopo

- editar `game_scarlett_master.exe`, assets, pacotes, DRM ou driver NVIDIA;
- declarar 60 FPS sem captura e medição repetível;
- esconder falhas de tradução para elevar artificialmente a contagem de FPS.

## Checklist de uma rodada de validação

1. Registrar hash do runtime, perfil, driver, cache e comando de execução.
2. Limpar apenas o namespace de cache de teste, nunca o diretório original.
3. Coletar log, PIX/ETW e duas capturas de tela da mesma cena.
4. Comparar p50/p95/p99, drops, dispatches e erros de tradução.
5. Promover uma mudança apenas se cena, estabilidade e métricas melhorarem.
