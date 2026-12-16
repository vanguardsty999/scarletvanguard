# Scarlet Vanguard

## Public source and releases

This repository contains source code, scripts and documentation only. It does
not contain game files, compiled launchers, shader caches or VODKA runtime
binaries. Those files are local build inputs or release assets and are kept out
of Git deliberately.

The current public package is **v0.3.5**. Its default **Padrão estável** profile
starts the bundled VODKA runtime with a separate cache and data directory; it
does not modify the user's game files. Download the release archive, extract it
fully, and start `ScarletVanguard-Launcher.exe` from its `bin` folder.

To build a release locally, provide the locally installed runtime at
`runtime\\vodka` (`vodka.exe`, `D3D12\\D3D12Core.dll` and its companion files),
then run `scripts\\build-public-package.ps1`. The generated archive is written
to `dist/` and remains untracked.

> **Experimental Xbox Series compatibility runtime for Windows x64**

![Scarlet Vanguard](assets/branding/scarlet-vanguard-banner.png)

Scarlet Vanguard is an open-source research superproject for studying how Xbox
Series workloads can be hosted on Windows x64. It brings independent loader,
HLE, shader-translation, D3D12, Vulkan, diagnostics and launcher research into
one repository with a shared build and publication policy.

> [!WARNING]
> This is experimental compatibility research, not an official product or a
> production emulator. Correctness, performance and title support are
> incomplete. Use only with software you are authorized to access; the project
> neither ships game files nor provides DRM circumvention.

## Current development status

| Area | Status | Notes |
| --- | --- | --- |
| Windows x64 toolchain | Partially validated | O launcher WPF compila localmente. O runtime Rust usa o alvo `x86_64-pc-windows-gnullvm`, que ainda requer uma toolchain MinGW completa para builds reproduzíveis nesta máquina. |
| XDK/HLE surface | In progress | Core process, input, storage and graphics interfaces are implemented incrementally. |
| D3D12/DXIL path | Experimental | Shader and pipeline preparation are available, but unsupported GPU paths remain. |
| NVIDIA runtime profile | Experimental | Cena 3D já foi observada no caminho NVIDIA local, mas medições recentes permanecem GPU-bound (~7–16 FPS, milhares de draws/frame) e não constituem compatibilidade concluída. |
| Descriptor window | Available for validation | O launcher expõe **NVIDIA Janela de Descritores** para testar remapeamento lógico→físico sem alterar o perfil NVIDIA estável. |
| Shader warm-up | Available | Offline translation and observed-pipeline warm-up report their progress. |
| Ray tracing / water lighting | Disabled by safe profile | Kept off until stable, measured runs exist. |
| Game compatibility | Per-title | No compatibility or performance guarantee. |

### Development priorities

- [x] One Git root and one validation/build surface for all runtime research.
- [x] Product launcher with configurable game-folder selection and readable logs.
- [x] Offline shader translation and cache/pipeline warm-up workflow.
- [ ] Eliminar os paths D3D12 incompletos de pipeline, indirect draws e compute.
- [ ] Validar o descriptor-window contra o heap solicitado pelo título (1.245.184 descritores) sem regressão visual.
- [ ] Reduzir a carga de milhares de draws/frame e o churn de residência de textura.
- [ ] Restaurar uma toolchain gnullvm/MinGW reproduzível para validar mudanças de runtime antes de empacotar.
- [ ] Estabelecer capturas PIX/ETW repetíveis para cada caminho promovido.

## Performance snapshot — Scarlet Vanguard rumo a 60 FPS+

![Current experimental performance](assets/metrics/current-performance.svg)

**60 FPS+ é uma meta, não um resultado atual.** Nas sessões locais recentes, a
cena foi apresentada, mas a RTX 3070 permaneceu próxima de saturação com cerca
de 5.500–7.000 draws/frame e frame times acima de 100 ms em cenas pesadas. O
trabalho pendente é tradução/correção de compute, descritores e redução de
overhead de submissão — não a remoção artificial de um limitador de FPS.

Os valores abaixo são observações locais de sessões separadas em 27 de novembro
de 2026 — não são benchmark e não são diretamente comparáveis entre runtimes.
A cena Victory ainda é dominada por residência de textura e tradução incompleta;
o resultado de menu do XCL não representa estabilidade no mapa ou em gameplay. Veja
[startup diagnosis](docs/STARTUP_CRASH_DIAGNOSIS.md) and
[streaming notes](docs/XBOX_STREAMING_AND_DX12.md) for the raw context.

## Architecture

```text
Xbox Series title
       |
       +-- HLE / loader / XDK surface emulation
       |
       +-- Shader translation and pipeline cache
       |
       +-- DirectStorage-style asset streaming
       v
Windows x64 + D3D12/DXGI or Vulkan + vendor driver
```

Scarlet Vanguard is a single Git superproject—not a group of submodules. The
source units share the root tooling and retain their original license material.

| Directory | Responsibility |
| --- | --- |
| `src/xcl/` | D3D12.X / DXIL compatibility-layer research |
| `src/victory-fork/` | Runtime NVIDIA/D3D12, streaming, pipeline e tradução de shader |
| `src/leonida/` | Vulkan-oriented research path and analysis tools |
| `scripts/` | Build, validation, measurement and launch workflows |
| `assets/` | Scarlet Vanguard branding and project-owned visual assets |
| `configs/` | Hardware profiles |
| `docs/` | Architecture notes, evidence and runbooks |

## Quick start

Requirements: Windows x64, Rust/MSVC and a legally obtained title stored
outside this repository.

```powershell
./scripts/validate.ps1 -Strict
./scripts/build.ps1 -Component victory

# Offline cache preparation. Run only while victory.exe is closed.
./scripts/victory-nvidia.ps1 -GameExe 'D:\Games\Title\game_scarlett_master.exe' -Preload

# Launch with the conservative NVIDIA profile.
./scripts/victory-nvidia.ps1 -GameExe 'D:\Games\Title\game_scarlett_master.exe'

# Optional: DLSS + frame generation from the git-ignored nvidia-sdk folder.
./scripts/play-full-framegen.ps1 -GameExe 'D:\Games\Title\game_scarlett_master.exe'
```

The launcher is built with `./scripts/build-launcher.ps1`. It displays the
Scarlet Vanguard banner by default and prefers a logo, splash or cover image
found in the selected game folder when one is available.

### Distribuição local

A raiz do projeto é o **setup principal de desenvolvimento**. Ela contém a
versão ativa de `ScarletVanguard-Launcher.exe`, `VanguardScarletX.exe` e
`runtime/`; inicie o launcher a partir dela durante desenvolvimento e testes.

`bin/` espelha esse setup como uma distribuição enxuta:

- `ScarletVanguard-Launcher.exe` e os arquivos `.dll/.json` correspondentes;
- `VanguardScarletX.exe` e `runtime/`, que contém configurações e caches locais;
- `backup-YYYYMMDD/`, no máximo um backup de rollback.

Ao publicar, empacote o conteúdo de `bin/`. Ao substituir uma versão, primeiro
valide a raiz e então sincronize os mesmos arquivos para `bin/`, preservando
apenas um backup consolidado.

Não copie caches ou executáveis do jogo para o repositório. Use o perfil
**NVIDIA Compatibilidade** como ponto de partida; selecione **NVIDIA Janela de
Descritores** somente para a rodada de validação do remapeamento de heap.

## Open source and attribution

Scarlet Vanguard is open source. The root repository is intentionally free of
game executables, game assets, extracted shaders, caches, logs and downloaded
SDKs. Contributions must preserve that rule and must retain upstream copyright
and license notices.

This project consolidates and adapts research from the following upstream
projects. They deserve direct credit for their foundations:

- [XCL](https://github.com/xcl-dev/xcl) — Xbox Series X|S-to-Windows
  compatibility-layer research; its attribution and license are retained in
  [`src/xcl/`](src/xcl/).
- [VIctory](https://github.com/Marvisak/VIctory) — original runtime foundation.
- [VIctory-NVIDIA](https://github.com/trustno1-coder/VIctory-NVIDIA) by
  trustno1-coder — NVIDIA-oriented base used by the consolidated Victory path.
- [victory-fork](https://github.com/fxceless/victory-fork) by fxceless —
  additional runtime, shader and diagnostics work incorporated during this
  project’s consolidation.
- The Leonida source tree and its third-party components — notices and licenses
  remain in [`src/leonida/`](src/leonida/).

The inclusion of a source unit does not change its upstream license. Before
redistributing a derivative or a binary, review the license files in each
`src/*` directory.

## Repository policy

- Do not commit games, keys, packages, extracted content, caches or captures.
- Keep reproducible source and scripts in Git; regenerate build output locally.
- Record hardware, driver, settings and methodology with every performance
  claim.
- Label upstream figures as upstream and local results as local observations.
- Report defects with logs stripped of private paths and proprietary content.

## Documentation

- [Runtime NVIDIA/D3D12](src/victory-fork/README.md)
- [Xbox streaming and D3D12](docs/XBOX_STREAMING_AND_DX12.md)
- [Performance runbook](docs/PERF_RUNBOOK.md)
- [Roadmap técnico](ROADMAP.md)
- [Startup crash diagnosis](docs/STARTUP_CRASH_DIAGNOSIS.md)
- [Platform abstraction](docs/PLATFORM_ABSTRACTION.md)
