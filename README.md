# Fronteris

> **Godot 4.8 .NET (`net10.0`, Forward+) 기반 정통 HD-2D 액션 RPG 프로토타입 · 에셋 핫스왑 & 렌더링 파이프라인**  
> *「옥토패스 트래블러 0」*, *「엘리엇의 모험: 천년의 이야기」* 감성의 3D 조형 디오라마, 100% 원형 보존 Hi-Bit 도트 캐릭터, 방사형 스킬트리, 플레이어 주도형 반개방형 월드를 하나의 프로젝트로 검증·구축하는 저장소입니다.

---

## 1. 기술 스택 및 개발 환경

| 영역 | 사양 및 도구 |
| :--- | :--- |
| **게임 엔진 / 언어** | Godot Engine `4.8.stable.mono` (Forward+ Vulkan) · C# (`net10.0`, `#nullable enable`) |
| **검증 GPU / OS** | NVIDIA GeForce RTX 3060 12GB (Vulkan 1.4.357) · Windows x64 |
| **3D 모델링 / 픽셀아트** | Blender `5.3.1` (헤드리스 `.glb` 생성) · Pixelorama · Krita |
| **로컬 AI 모션 파이프라인** | ComfyUI `v0.16.4` (`.venv` Python 3.12, `torch 2.10.0+cu130`) · Animagine-XL 3.1 · Pixel-Art-XL · IP-Adapter Plus (`K+V w/ C penalty`) · ControlNet OpenPose |
| **오픈소스 VFX / 영상** | `patch-gg/pixelfx` `v0.3.1` (MIT, `tools/vendor/pixelfx/` 격리, 비-MIT 폰트 제외) · `ffmpeg 9.1` |
| **버전 관리** | Git + Git LFS (`.kra`, `.pxo`, `.blend`, `.glb`, `.png`, `.jpg` 등 대용량 아트 자산 분리 추적) |

---

## 2. 디렉터리 구조

```text
Fronteris/
├── art_src/                          # 원본 아트 작업 파일 (Godot 스캔 제외)
│   ├── palettes/                     # 공유 팔레트 (.gpl / .pal)
│   ├── 01_krita/                     # 컨셉 원화 (.kra)
│   ├── 02_pixelorama/                # 캐릭터·텍스처 원본 (.pxo)
│   ├── 03_blender/                   # 3D 배경·모듈러 키트 원본 (.blend)
│   ├── characters/                   # 사용자 제작 9종 캐릭터 원본 RGBA PNG
│   ├── comfy_inputs/                 # 직업별 크로마키 참조본 & 30f OpenPose 가이드
│   └── wip/                          # (Git 제외) 프레임 배치 생성 작업·백업본
├── game/                             # Godot 4.8 .NET 프로젝트 루트 (project.godot)
│   ├── scenes/
│   │   ├── opening_screen.tscn       # [Main] 일식 침식 디졸브 오프닝 씬
│   │   ├── smoke_test.tscn           # 파이프라인 스모크 테스트 씬
│   │   ├── hd2d_lookdev.tscn         # HD-2D 룩뎁 · 전투/스킬/직업 통합 테스트 씬
│   │   ├── hd2d_diorama_benchmark.tscn # [Benchmark] 20m×20m 정통 HD-2D 디오라마 기준 씬
│   │   ├── ui/skill_tree_overlay.tscn # 방사형 스킬트리 오버레이 UI
│   │   └── world/                    # 반개방형 초반 버티컬 슬라이스 (world_root + 3개 맵 + 거점 프리팹)
│   ├── assets/
│   │   ├── models/diorama/           # Blender 5.3.1 조형 .glb 21종 (외부 .tres 자동 바인딩)
│   │   ├── textures/{diorama,env,hd2d}/ # 무손실 심리스 픽셀 PBR 텍스처
│   │   ├── materials/{diorama,env,hd2d}/ # 외부 공용 .tres 머티리얼 (.tscn 인라인 0건)
│   │   ├── shaders/                  # HD-2D 전용 셰이더 8종
│   │   ├── sprites/classes/          # 기본 5종 직업 30f 전신 스트립(anims/) + _normal.png
│   │   ├── sprites/roster_v2/        # 사용자 제작 9종 원본 캐릭터 무손실 정규화 + _normal.png
│   │   ├── sprites/{monsters,npcs,props}/ # 핫스왑 대응 월드 스프라이트 슬롯
│   │   └── vfx/{pixelfx,status,env}/ # 전투/환경 도트 VFX & 상태이상 스트립
│   └── src/
│       ├── Classes/                  # 직업 카탈로그 & anims.json 매니페스트 모델
│       ├── Lookdev/                  # 플레이어, 다중 모션 FSM, 자동 DoF 카메라, 스킬 시전, 디오라마 컨트롤러
│       ├── Skills/                   # 순수 C# 방사형 스킬트리 코어 (데이터·상태·컴파일러 3계층)
│       ├── UI/                       # 오프닝 연출 & 방사형 스킬 그래프 캔버스
│       ├── Vfx/                      # 데이터 주도 pixelfx 시트 로더 & 루프 노드
│       └── World/                    # 반개방형 월드 그래프, 영구 상태, 수면 평면 반사, 경직 CC, 핫스왑 비주얼
├── tools/                            # Blender/Python/Godot 자동화 및 녹화·검증 스크립트 27종
├── captures/                         # (Git 제외) 단계별 스틸·비교 시트·30fps MP4/GIF·검증 리포트
├── ASSET_SWAP_GUIDE.md               # 몬스터·NPC·배경·VFX·디오라마 100% 외부 PNG/GLB 교체 매뉴얼
└── THIRD_PARTY_NOTICES.md            # patch-gg/pixelfx MIT 라이선스 및 저작권 고지
```

---

## 3. 핵심 구현 시스템 요약

### ① 정통 HD-2D 디오라마 벤치마크 (`game/scenes/hd2d_diorama_benchmark.tscn`)
- **21종 Blender 5.3.1 3D 조형 `.glb` (씬 61인스턴스):** 단순 직육면체 건물·2D 평면 카드 나무·원뿔/구체 나무를 완전 배제하고, 2층 돌출 목골 선술집·슬레이트 기와 길드 홀·줄무늬 천막 베이커리·아치형 돌다리·7단 돌계단/옹벽·입체 다층 활엽/가을 나무·절벽 암반·생활 프롭으로 `20m × 20m` 3단 강변 마을 광장을 구성했습니다.
- **100% 외부 핫스왑 PBR & 전용 셰이더:** 채도를 절제한 옥토패스 톤 `128×128` 심리스 픽셀 PBR 52장과 외부 `.tres` 19종을 슬롯명 매칭으로 자동 바인딩합니다. 4계층 월드좌표 픽셀 디더 바닥([`hd2d_diorama_ground.gdshader`](game/assets/shaders/hd2d_diorama_ground.gdshader))과 굴절·평면 반사 S자 개울([`hd2d_diorama_water.gdshader`](game/assets/shaders/hd2d_diorama_water.gdshader))을 적용했습니다.
- **망원 미니어처 카메라 + Forward+ 고급 조명:** 기본 `FOV 24°`(`20°/24°/28°` 전환), 자동 DoF, `AgX` 톤매퍼, `SSAO + SSIL`, 대각선 `VolumetricFog` 황금빛 빛줄기, 3종 시간대(맑은 오후 / 옥토패스 황혼 / 등불 심야)를 모두 켠 상태에서 **RTX 3060 `1280×720` 평균 `294.9 FPS` (`3.39ms`, `p95 = 236.7 FPS`)**를 실측했습니다.

### ② 사용자 제작 9종 원본 캐릭터 무손실 통합 (`roster_v2/`) & 5종 직업 150프레임 전신 모션 (`classes/`)
- **9종 원본 무손실 로스터 (`game/assets/sprites/roster_v2/`):** `art_src/characters/`의 9종 투명 PNG 원본(`holy_knight`, `priest`, `archer`, `fire_wizard`, `flame_rogue`, `axe_warrior`, `fox_enchanter`, `lunar_striker`, `shadow_witch`)을 SDXL 재그리기 없이 위상 정렬 `Nearest` 리샘플링으로 `256×256`(발바닥 `y=244`, 1px 외곽선 평탄 법선 보호 `base_normal.png`) 정규화하여 디오라마 위에서 실시간 전환·보행 검증할 수 있습니다.
- **기본 5종 직업 30f 전신 스트립 (`game/assets/sprites/classes/`):** `paladin`, `priest`, `archer`, `fire_elementalist`, `flame_rogue` 5종 모두 5클립(`idle 6f`, `walk 6f`, `attack_1 6f`, `dash 4f`, `skill_q 8f`) 총 **150프레임 가로 스트립(25개) + 탄젠트 공간 노멀맵(25개)**을 무손실 임포트하고, 3단계 우선순위(`FullSheetAnims` → `PartRig` → `LegacySheet`)로 자동 구동합니다.

### ③ 방사형 스킬트리 C# 코어 & UI (`game/src/Skills/`, `game/scenes/ui/skill_tree_overlay.tscn`)
- 데이터(`SkillNodeData`, `SkillTreeData`) · 빌드 상태(`SkillBuildState`, 3프리셋) · 평가/컴파일러(`SkillTreeEvaluator`, `SkillCompiler`) 3계층 순수 C# 아키텍처.
- 중앙 `core_oath` 기점 14개 노드·초기 15 SP 스타터 트리, 배타 진화(`ExclusiveGroupId`), 태그 변이(`MutatedTags`: 예 — 일식 참격파의 `[Projectile]` 주입 및 투사체 시너지), 계열 경계 OR 융합 노드, 고아 방지 환불 검증(`T1~T5` 단위 테스트 전원 통과).

### ④ 최소 스토리 · 플레이어 주도 반개방형 월드 & 시각적 경직(CC) (`game/src/World/`, `game/scenes/world/`)
- **반개방형 월드 그래프 (`WorldGraphData.cs`):** 시작 공터(`01_tutorial_glade`) ↔ 거점 마을(`02_starter_town`) ↔ 개척 들판(`03_frontier_plains`) 3개 플레이 맵과 3갈래 분기 포함 총 9노드 월드, 혼합형 3종 연결(경계 이동 / 상호작용 입구 / 봉인 포탈).
- **영구 월드 상태 (`WorldProgressState.cs`):** 채집(목재/석재), 꺼진 모닥불 점화, 거점 시설 건설, 유물 발견 및 포탈 개방, 지역 북마크가 맵 전환 후에도 영구 유지됩니다.
- **시각적 경직(CC) 시스템 (`CrowdControlState.cs`):** `[경직]` 텍스트 팝업을 완전 제거하고, 피격 대상의 몸체 틸트 반동·계단식 진동·채도 억제 틴트·머리 위 회전 별 픽셀 아이콘(`vfx_status_stagger.png`)·몬스터 AI 일시 정지·`stagger`/`hurt` 스프라이트 핫스왑 훅으로 통합했습니다 (`W_T1~W_T6` 단위 테스트 전원 통과).

---

## 4. 빠른 실행 및 조작 가이드

### C# 빌드
```powershell
dotnet build d:/Fronteris/game/Fronteris.csproj
```

### 주요 씬 목록
| 씬 경로 (`game/` 기준) | 용도 |
| :--- | :--- |
| `scenes/opening_screen.tscn` | 메인 진입점 — 밝은/어두운 일식 침식 디졸브 오프닝 |
| `scenes/hd2d_diorama_benchmark.tscn` | 정통 HD-2D 20m×20m 디오라마 벤치마크 + 9종 원본 캐릭터 체험 |
| `scenes/world/world_root.tscn` | 최소 스토리 반개방형 월드 버티컬 슬라이스 (`01 → 02 → 03`) |
| `scenes/hd2d_lookdev.tscn` | 5종 직업 전투·스킬트리(`K`)·허수아비·환경 룩뎁 테스트 |
| `scenes/smoke_test.tscn` | 초기 Godot 4.8 .NET / 픽셀 필터 / 그림자 스모크 테스트 |

### 주요 조작키
| 환경 | 단축키 | 동작 |
| :--- | :--- | :--- |
| **공통 이동** | `W` `A` `S` `D` / 방향키, `Shift` | 이동 / 달리기 (`hd2d_lookdev`·월드에서는 `Space` 점프) |
| **디오라마 벤치마크** | `1` `2` `3` | 시간대 전환 (맑은 오후 / 옥토패스 황혼 / 등불 심야) |
| **디오라마 벤치마크** | `F1` `F2` `F3` | 망원 카메라 FOV 전환 (`20°` / `24°` / `28°`) |
| **디오라마 벤치마크** | `Tab`, `[` `]`, `Shift+1~3`, `4~9`, `Numpad 1~9` | 사용자 제작 9종 원본 캐릭터 실시간 전환 |
| **디오라마 벤치마크** | `L` / `H` | 등불 토글 / 상단 HUD 숨기기 |
| **룩뎁 & 월드** | `J` / `Q` / `E` / `R` | 기본 2타 콤보 / 주력 스킬 / 대시 / 방어 스킬 |
| **룩뎁 & 월드** | `K` / `M` / `F` / `6~0` | 방사형 스킬트리 / 월드 지도 / 상호작용·채집·건설 / 5종 직업 전환 |

> **에셋 교체·재생성 가이드:** 몬스터·NPC·배경·VFX·디오라마 3D `.glb`·9종 캐릭터를 직접 제작한 파일로 덮어쓰는 방법과 CLI 명령은 [`ASSET_SWAP_GUIDE.md`](ASSET_SWAP_GUIDE.md)를 참고하세요. 오픈소스 VFX 라이선스 전문은 [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md)에 수록되어 있습니다.

---

## 5. 처음부터 지금까지의 개발 여정 (상세 타임라인)

아래는 프로젝트 폴더 구조 설계부터 최신 HD-2D 디오라마 벤치마크 달성까지, 실제 진행 순서·발생한 시행착오·원인 진단·해결 과정을 빠짐없이 정리한 전체 개발 로그입니다.

### Phase 1. 프로젝트 뼈대 설계 · Git/LFS 초기화 · 2.5D 픽셀 선명도 스모크 테스트 (`2026-12-28`, `c5ebf32`)
- **폴더 구조 분리:** 원본 아트(`art_src/{palettes,01_krita,02_pixelorama,03_blender}`)와 Godot 4.8 .NET 프로젝트 루트(`game/{assets/{models,textures,sprites},src}`)를 물리적으로 분리하여 Godot 자동 스캔 오염을 차단하고, `.gitignore` 및 대용량 바이너리용 `.gitattributes`(Git LFS)를 구성했습니다.
- **2.5D 픽셀 선명도 3종 세팅 검증:** 2D 프로젝트 기본 필터(`Nearest`)가 3D 노드에 자동 전파되지 않는 Godot 특성을 고려해, `Sprite3D`의 `TextureFilter = Nearest` + `Shaded = true` + `AlphaCut = OpaquePrepass`, 3D 머티리얼의 `Nearest`/`Nearest Mipmap` 필터를 적용했습니다.
- **스모크 테스트 4종 통과 & 첫 업로드:** `TestBoot.cs` C# 컴파일 확인, `1m×1m` 큐브와 `64×64` 도트 타일 정합, `Sprite3D` 실시간 실루엣 그림자 투사, 쿼터뷰 카메라 시점을 `smoke_test.tscn`에서 검증한 뒤 원격 Fronteris GitHub 저장소에 첫 푸시를 완료했습니다.

### Phase 2. 오프닝 씬 침식 디졸브 연출 구축 (`2026-12-28`, `d918fe9`)
- **무손실 임포트 & 셰이더:** `opening_light.jpg`와 `opening_dark.jpg`의 VRAM 2중 열화를 막기 위해 `.import`를 무손실(`compress/mode=0`)로 전환하고, 우측 상단 일식 지점(`vec2(0.85, 0.15)`)에서 좌측 하단으로 2옥타브 Value Noise를 섞어 붉은 발광 경계로 침식하는 `opening_dissolve.gdshader`를 작성했습니다.
- **상태 제어 (`OpeningScreen.cs`):** 공유 `ShaderMaterial` 오염 방지용 `.Duplicate()`, 페이드인 → 밝은 화면 유지 → 침식 디졸브 → 안내 문구 무한 점멸 시퀀스와 1차 입력 즉시 스킵 / 2차 입력 다음 씬 전환 흐름을 완성하고 메인 씬으로 연결했습니다.

### Phase 3. HD-2D 1차 룩뎁 디오라마 (`hd2d_lookdev.tscn`) 구축 (`2026-12-28`, `d918fe9`)
- **2:1 정수 텍셀 밀도 확립:** 배경 `128 PPU`(1m당 `128×128`) vs 캐릭터 `64 PPU`(`pixel_size = 0.015625`) 비율을 표준으로 정하고, 자갈길·기와지붕·목재 회벽 3종 심리스 픽셀 PBR(`albedo`/`normal`/`roughness`)과 외부 `.tres` 머티리얼을 제작했습니다.
- **플레이어 & 자동 초점 카메라:** 2등신 SD 모험가 플레이스홀더, `Hd2dPlayerController.cs`(WASD/Shift/Space), `Hd2dCameraRig.cs`(플레이어 거리 연동 자동 DoF), `Hd2dLookdevController.cs`(`1~5` 렌더링·시간대 토글, `L` 휴대 등불)를 통합해 Forward+ 실렌더링을 검증했습니다.

### Phase 4. 방사형 스킬트리 C# 코어 & 필드 스킬 시전 연동 (`2026-12-28`)
- **3계층 순수 C# 설계 (`src/Skills/`):** `SkillNodeData`/`SkillTreeData`(정의) · `SkillBuildState`(투자/3프리셋) · `SkillTreeEvaluator`/`SkillCompiler`(규칙 검증 및 런타임 스펙 산출)로 분리하고, 중앙 `core_oath` 기점 14개 노드·초기 15 SP 스타터 트리를 구성했습니다.
- **복합 시너지 검증:** 상호 배타 진화(`atk_evo_crimson` vs `atk_evo_crescent`), 진화에 의한 `[Projectile]`/`[Flame]` 태그 변이(`MutatedTags`) 및 멀티 투사체 패시브 자동 연동, OR 조건 경계 융합 노드(`bridge_cyclone_dash`), 선행 조건 보호 환불 로직을 구현하고 `T1~T5` 단위 테스트 전원 통과를 확인했습니다.
- **방사형 UI & 필드 타격:** `K` 키로 여는 `skill_tree_overlay.tscn`(`RadialSkillGraphCanvas.cs`)과 `Hd2dSkillCaster.cs` / `SkillTargetDummy.cs`를 연결해 스킬트리 투자 결과가 필드 `Q`/`E`/`R` 시전 수치와 연출에 즉시 반영되게 했습니다.

### Phase 5. 기본 5종 캐릭터 1차 투입 → 고밀도 신버전 교체 & 파츠 리그 구축 (`2026-12-28`, `319c688` → `88f1a5b`)
- **1차 투입 & 원본 이관 (`319c688`):** 다운로드 폴더의 5종 원본(`holy knight`→성기사, `mage`→사제, `archer`→아처, `fire Wizard`→불의 정령술사, `rogue`→도적)을 4변 외곽 연결 BFS 누끼로 내부 외곽선을 100% 보존해 4×4 시트(`sheet.png`)로 구축하고, 원본 파일을 `art_src/characters/`로 체계적으로 이관했습니다.
- **신버전 고밀도 교체 & 파츠 리그 (`88f1a5b`):** 한층 정교해진 신버전 5종(아호게 성기사, 구릿빛 아처, 미소 짓는 불정령술사, 벚꽃 의상·분홍 카타나 여우불 도적, 고밀도 사제)을 시각 검증 후 `128×128`(발바닥 `y=118`) 규격으로 통일하고, 신장이 유독 컸던 도적 비율을 5종 균형에 맞춰 정규화했습니다. 동시에 `body`/`weapon_main`/`weapon_sub` 파츠 분리와 `SubViewport` 기반 `Hd2dPixelCharacterRig`(`PartRig`)를 도입했습니다.

### Phase 6. 전신 다중 모션 플레이어(`anims/`) & 로컬 RTX 3060 ComfyUI/SDXL 환경 구축 (`2026-12-28`, `ed1572d`)
- **3단계 자동 폴백 플레이어:** `ClassAnimManifest.cs` + `CharacterAnimPlayer.cs`를 구축해 `anims/anims.json` 전신 스트립(`FullSheetAnims`) → `PartRig` → `LegacySheet` 순으로 자동 전환되고, 60fps 연속 스케일 보간 없이 `anims.json`의 계단식 정수 프레임·2타 콤보 입력 버퍼·`hitFrames` 타격 이벤트로 동작하게 했습니다.
- **로컬 ComfyUI `.venv` 복구 & 모델 5종 연동:** ComfyUI Desktop 본체(`v0.16.4`)와 시스템 Python 3.11을 건드리지 않고 `C:\Users\yt\ComfyUI\.venv`(Python 3.12 + `torch 2.10.0+cu130`)를 독립 복구해 CUDA 동작을 검증했습니다. `ComfyUI_IPAdapter_plus` 중복 로드를 정리하고, `E:\ComfyUI_Models\`에 SDXL 필수 모델 5종(`animagine-xl-3.1`, `pixel-art-xl`, `CLIP-ViT-H-14`, `ip-adapter-plus_sdxl_vit-h`, `xinsir-controlnet-openpose-sdxl-1.0`)을 연동했습니다.
- **VRAM 안전 실행 표준화:** RTX 3060 12GB에서 OOM 없이 안정 구동하는 `tools/start_comfy_rtx3060.ps1`(`--disable-dynamic-vram --lowvram --reserve-vram 1.5`, `batch_size=1`, 6프레임마다 5초 쿨다운, GPU `>= 78°C` 안전 중단, 생성 직후 서버 종료 후 Godot 실행) 원칙을 확립했습니다.

### Phase 7. 성기사(`paladin`) 2장 게이트 → 22f 파일럿 → 4대 폴리싱 30프레임 완성 (`2026-12-29`, `de5569c`)
- **배경 오염 차단 & 22f 파일럿:** `IPAdapterAdvanced.attn_mask` 대신 순수 `#00FF00` 초록 배경 참조본과 Animagine-XL 3.1 Danbooru 태그로 전환해 동적 모션 실루엣 잘림을 해결했습니다. `postprocess_sdxl_frame.py`에 4변 외곽 BFS + 닫힌 내부 크로마키 포켓 제거 + 1px Despill + `base.png` 팔레트 고정을 결합해 22프레임(`idle 6f`, `walk 6f`, `attack_1 6f`, `dash 4f`, 소요 `819s`, 피크 `70.6°C`)을 생성하고 `anims/` 핫스왑을 실증했습니다.
- **4대 폴리싱으로 30f 완성:** 파일럿 쇼케이스 검수에서 드러난 4가지 과제를 모두 해결했습니다.
  1. **보일링 100% 제거 (`stabilize_sprite_frames.py`):** 앵커 기반 Head-Lock으로 `idle` (`49.38% → 0.00%`) · `walk` (`75.75% → 0.00%`) 얼굴·방패 떨림을 제거.
  2. **황혼 백화 방지 & 외곽선 보호 (`hd2d_pixel_sprite.gdshader`):** 하이라이트 Soft-Knee 클램프, 1px 어두운 외곽선 조명 감쇠 보호, 발밑 `32×16` 도트 접촉 그림자 추가.
  3. **`attack_1 [4/6]` 튐 교정:** 확대·명도 튐이 있던 4번 프레임을 일관된 비율·톤으로 재정비.
  4. **`skill_q` 360° 회전베기 8f 신설:** `hitFrames=[2, 4, 6]` 다단 회전베기 전용 스트립 추가로 총 30프레임 풀세트 확립.

### Phase 8. HD-2D 환경 5단계 · 최소 스토리 반개방형 초반 월드 버티컬 슬라이스 (`2026-12-29`)
- **환경 5단계 공통 파이프라인:** `hd2d_ground_blend.gdshader`(4레이어 픽셀 디더 바닥), `hd2d_pixel_foliage.gdshader`(8fps 스웨이 픽셀 풀), `generate_sprite_normals.py`(성기사 5종 `_normal.png` 자동 생성 및 1px 외곽선 평탄 보호), `hd2d_pixel_water.gdshader`(파문·반사 수면), 굴뚝 연기·부유 먼지 `GPUParticles3D`를 `hd2d_lookdev.tscn`과 초반 3맵에 동시 적용했습니다.
- **플레이어 주도형 월드 구축:** 강제 대사·선형 퀘스트 벽 대신 꺼진 모닥불·비어 있는 거점 터·채집물·봉인된 포탈 같은 환경 단서 중심으로 `01_tutorial_glade` ↔ `02_starter_town` ↔ `03_frontier_plains`와 9노드 월드 그래프(`WorldGraphData`), 영구 상태(`WorldProgressState`), 3단계 핫스왑 비주얼(`WorldSpriteVisual`), `ASSET_SWAP_GUIDE.md`를 완성했습니다.

### Phase 9. V2 전면 개편(`patch-gg/pixelfx` 통합) → V3 5대 엔진 청소 (`2026-12-29`, `e36498c`)
- **V2 근본 버그 진단 & `pixelfx` 통합:**
  - *평지 발밑 푸른 물웅덩이 버그:* `paladin/anims/walk.png` 하단에 SDXL 바닥 그림자가 밝은 청색으로 양자화된 684픽셀 잔여물이 구워져 있던 직접 원인을 찾아 완전 제거하고 `walk_normal.png`를 재생성했습니다.
  - *가짜 야간 조명 수정:* `Night` 프리셋의 과도한 하늘 환경광과 넓은 가로등 반경을 재조정해 깊은 심야 대비와 `_normal.png` 입체 음영을 확립했습니다.
  - *`patch-gg/pixelfx` 통합:* `tools/vendor/pixelfx/`에 격리 클론(비-MIT 폰트 `gallery/fonts/` 완전 배제, `THIRD_PARTY_NOTICES.md` 기록) 후 `extract_pixelfx_vfx.py`로 13종 전투·환경 도트 VFX 시트를 추출·연동했습니다.
- **V3 5대 엔진 청소 (`e36498c`):**
  1. 거대 불투명 연기를 `0.24m` 크기로 약 80% 축소·반투명화(`alpha <= 0.30`)하고 전경 지붕 굴뚝 제거.
  2. 얼음판 물·톱니 시냇물을 `CarvedBasinTerrain` + `CurvedWaterMesh` + `DEPTH_TEXTURE`/`SCREEN_TEXTURE` Beer-Lambert 투과 수면 및 프레넬 반사 캡(`0.14~0.35`)으로 전면 재튜닝.
  3. 3맵 지형 높낮이·경사 계단/다리 램프 정비(그림자 뜸/파묻힘 0건), 바닥 디더링 완화, DoF·전투 VFX·UI 겹침 정밀 청소.

### Phase 10. 범용 클래스 파이프라인 확립 & 5종 기본 직업(150f + 노멀맵 25종) 전원 완성 (`2026-12-30`, `525213e` → `ba81aeb` → `bb7bde3` → `priest`)
- **범용 파이프라인 & `flame_rogue` 30f (`525213e`):** `class_sprite_configs.json`, `gen_class_comfy_inputs.py`, `run_comfy_class_batch.py`, `record_class_showcase.gd`로 `--class <id>` 자동화를 범용화하고 벚꽃 카타나 여우불 도적 30f + `_normal.png` 5종을 완성했습니다.
- **`archer` 30f 마젠타 크로마키 실증 & `archer_polish` (`ba81aeb`):** 숲녹색 후드 보호용 최초 마젠타(`#FF00FF`) 크로마키(라운드트립 100.0% 무손실)를 성공시킨 뒤, 쇼케이스 육안 검수에서 잡힌 4대 결함(웅크림 축소 팝·활 실종, `walk` 종종걸음 보폭·분홍 바닥 그림자, 형광 막대 화살·`10000` 팝업 겹침·HUD `[Q] 회전베기` 오표기, 대시 급종료·거대 먼지 구름)을 전면 보정(`H_idle=82px` 직립 신장 잠금, 접촉 보폭 `3.92×` 확장, 직업별 HUD 스킬명 분리)했습니다.
- **시각적 경직(CC) & IP-Adapter 디자인 고정 업그레이드 → `fire_elementalist_polish` (`bb7bde3`):**
  - 1차 배치에서 나타난 클립 간 의상 변형을 해결하기 위해 `IPAdapterAdvanced`를 `embeds_scaling="K+V w/ C penalty"`, `weight=0.83~0.87`, `end_at=0.86~0.90` + 불변 외형 앵커(`immutable_identity_anchor`) + 3/4 전면 시점 OpenPose로 업그레이드하여 `fire_elementalist` 30f를 재정비했습니다.
  - 데미지 팝업 `[경직]` 텍스트를 전면 제거하고 `CrowdControlState` 기반 몸체 반동·진동·틴트·회전 별 픽셀 아이콘(`vfx_status_stagger.png`)·AI 정지·`stagger`/`hurt` 핫스왑 훅을 공용화했습니다.
- **마지막 기본 직업 `priest` 30f 완성:** 업그레이드된 디자인 고정 파이프라인으로 사제(지팡이·흰 비둘기) 30f + `_normal.png` 5종 + 성광 심판 VFX 연동을 마쳐 **기본 5종 전원 `FullSheetAnims + NormalMap=true` (총 150프레임)**를 달성했습니다.

### Phase 11. 정통 HD-2D 20m × 20m 디오라마 벤치마크 & 9종 원본 캐릭터 무손실 통합 (`2026-12-30`, 최신)
- **탈(脫) 박스·탈 2D 카드 나무 전환:** 기존 임시 3맵과 5종 `anims/`를 그대로 보존한 채, *「옥토패스 트래블러 0」* / *「엘리엇의 모험」* 수준의 기준 화면 1개(`hd2d_diorama_benchmark.tscn`)를 독립 구축했습니다.
- **Blender 5.3.1 21종 `.glb` & 차분한 픽셀 PBR 52장:** 2층 목골 선술집·슬레이트 기와 길드 홀·줄무늬 천막 베이커리·아치형 돌다리·7단 돌계단·입체 다층 수목·절벽·생활 프롭 21종(씬 61인스턴스)과 외부 `.tres` 19종을 연결했습니다.
- **9종 사용자 원본 캐릭터 0% 훼손 배치 (`roster_v2/`):** `art_src/characters/`에 모인 9종 원본(기존 5종 + 신규 4종: `axe_warrior`, `fox_enchanter`, `lunar_striker`, `shadow_witch`)을 SDXL 재그리기 없이 위상 정렬 `Nearest` 정규화 및 1px 외곽선 평탄 법선 보호 노멀맵으로 통합해 `D5` 1:1 검증 및 `D4` 9인 3단 배치를 통과했습니다.
- **Forward+ 실렌더링 정밀 디버깅 & 최종 검증:**
  - 1차 렌더에서 발견된 광장 바닥 단색화·플레이어 낙하의 근본 원인이 `terrain_diorama_base.glb` 오픈 그리드에 대한 Blender `recalc_face_normals`의 `-Y` 법선 반전(백페이스 컬링)임을 진단해 상향 `+Y` 법선 강제로 해결.
  - 전경 수면 흰 보케 점 현상을 자동 DoF 근거리 경계 조정 + 전용 `hd2d_diorama_water.gdshader` 미세 윤슬로 제거, 길드 홀 포치 기둥 뒤 `D4` 가림 조정, 7단 돌계단 수직 턱 걸림을 32° 매끄러운 램프 콜라이더로 해소.
  - 최종적으로 **RTX 3060 1280×720 Forward+ (`AgX + SSAO + SSIL + VolumetricFog + 평면 수면 반사`) 평균 `294.9 FPS`**, `dotnet build` **0 경고 / 0 오류**, `T1~T5` & `W_T1~W_T6` 전원 PASS, `D1~D6` 전수 육안 검수 및 30fps `15.4s` 쇼케이스 영상(`diorama_benchmark_showcase.mp4`/`.gif`)까지 완결했습니다.
