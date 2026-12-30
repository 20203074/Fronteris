# Fronteris

> **Godot 4.8 .NET (`net10.0`, Forward+) 기반 개인·파티 자유 개척 HD-2D 액션 RPG 프로토타입 · 실시간 ENet 멀티플레이 & 에셋 핫스왑 파이프라인**  
> *「옥토패스 트래블러 0」*, *「엘리엇의 모험: 천년의 이야기」* 감성의 3D 조형 디오라마, 100% 원형 보존 Hi-Bit 도트 캐릭터, 방사형 스킬트리, 동심원 3링 자유 개척 월드, 모험가 길드 18단계 등급(`E-`~`S+`)·`0G` 부산물 경제, 지역별 월드 보스, 그리고 실제 `ENetMultiplayerPeer` 2~4인 협동 멀티플레이를 하나의 프로젝트로 검증·구축하는 저장소입니다.

---

## 1. 기술 스택 및 개발 환경

| 영역 | 사양 및 도구 |
| :--- | :--- |
| **게임 엔진 / 언어** | Godot Engine `4.8.stable.mono` (Forward+ Vulkan) · C# (`net10.0`, `#nullable enable`) |
| **검증 GPU / OS** | NVIDIA GeForce RTX 3060 12GB (Vulkan 1.4.357) · Windows x64 |
| **멀티플레이 / 영구 저장** | Godot 4.8 `ENetMultiplayerPeer` (UDP `:24560`, 최대 4인) · `PacketPeerUdp` LAN 초대 코드 비콘 (`:24561`) · `OfflineMultiplayerPeer` · 원자적 로컬 JSON 세이브 v2 (`user://saves/`) |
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
│   ├── comfy_inputs/                 # (Git 제외) 직업별 크로마키 참조본 & 30f OpenPose 가이드
│   └── wip/                          # (Git 제외) 프레임 배치 생성 작업·백업본
├── game/                             # Godot 4.8 .NET 프로젝트 루트 (project.godot)
│   ├── scenes/
│   │   ├── opening_screen.tscn       # [Main] 일식 침식 디졸브 오프닝 씬
│   │   ├── smoke_test.tscn           # 파이프라인 스모크 테스트 씬
│   │   ├── hd2d_lookdev.tscn         # HD-2D 룩뎁 · 전투/스킬/직업 통합 테스트 씬
│   │   ├── hd2d_diorama_benchmark.tscn # [Benchmark] 20m×20m 정통 HD-2D 디오라마 기준 씬
│   │   ├── ui/skill_tree_overlay.tscn # 방사형 스킬트리 오버레이 UI
│   │   └── world/                    # 동심원 3링 자유 개척 월드 (world_root + 00 대도시 / 01 동부 / 02 북부 + 구버전 3맵)
│   ├── assets/
│   │   ├── models/diorama/           # Blender 5.3.1 조형 .glb (건물·세계수·역마차·케이블카·분수대·길드 회관·보스 석주 등)
│   │   ├── textures/{diorama,env,hd2d}/ # 무손실 심리스 픽셀 PBR 텍스처
│   │   ├── materials/{diorama,env,hd2d}/ # 외부 공용 .tres 머티리얼 (.tscn 인라인 0건)
│   │   ├── shaders/                  # HD-2D 전용 셰이더 10종 (지형·수면·분수대·전이석 오라·도트 라이팅·디졸브 등)
│   │   ├── sprites/classes/          # 기본 5종 직업 30f 전신 스트립(anims/) + _normal.png
│   │   ├── sprites/roster_v2/        # 사용자 제작 9종 원본 캐릭터 무손실 정규화 + _normal.png
│   │   ├── sprites/bosses/           # 지역별 월드 보스 2종 192×192 스프라이트 + _normal.png (핫스왑 규격)
│   │   ├── sprites/{monsters,npcs,props}/ # 핫스왑 대응 월드 스프라이트 슬롯
│   │   └── vfx/{pixelfx,status,env}/ # 전투/환경 도트 VFX & 상태이상 스트립
│   └── src/
│       ├── Classes/                  # 직업 카탈로그 & anims.json 매니페스트 모델
│       ├── Lookdev/                  # 플레이어, 다중 모션 FSM, 자동 DoF 카메라, 스킬 시전(원격 VFX 지원), 디오라마 컨트롤러
│       ├── Skills/                   # 순수 C# 방사형 스킬트리 코어 (데이터·상태·컴파일러 3계층)
│       ├── UI/                       # 오프닝 연출 & 방사형 스킬 그래프 캔버스
│       ├── Vfx/                      # 데이터 주도 pixelfx 시트 로더 & 루프 노드
│       └── World/                    # 동심원 3링 월드, 모험가 길드·18단계 등급, 월드 보스, 원자적 세이브 v2, ENet 2~4인 멀티플레이
├── tools/                            # Blender/Python/Godot/PowerShell 자동화, 라이브 2P E2E 및 30fps 녹화 스크립트
├── captures/                         # (Git 제외) 단계별 스틸·비교 시트·30fps MP4/GIF·검증 리포트
├── ASSET_SWAP_GUIDE.md               # 몬스터·월드 보스·NPC·배경·VFX·디오라마 100% 외부 PNG/GLB 교체 매뉴얼
└── THIRD_PARTY_NOTICES.md            # patch-gg/pixelfx MIT 라이선스 및 저작권 고지
```

---

## 3. 핵심 구현 시스템 요약

### ① 정통 HD-2D 디오라마 벤치마크 (`game/scenes/hd2d_diorama_benchmark.tscn`)
- **21종 Blender 5.3.1 3D 조형 `.glb` (씬 61인스턴스):** 단순 직육면체 건물·2D 평면 카드 나무·원뿔/구체 나무를 완전 배제하고, 2층 돌출 목골 선술집·슬레이트 기와 길드 홀·줄무늬 천막 베이커리·아치형 돌다리·7단 돌계단/옹벽·입체 다층 활엽/가을 나무·절벽 암반·생활 프롭으로 `20m × 20m` 3단 강변 마을 광장을 구성했습니다.
- **100% 외부 핫스왑 PBR & 전용 셰이더:** 채도를 절제한 옥토패스 톤 `128×128` 심리스 픽셀 PBR과 외부 `.tres` 머티리얼을 슬롯명 매칭으로 자동 바인딩합니다. 4계층 월드좌표 픽셀 디더 바닥([`hd2d_diorama_ground.gdshader`](game/assets/shaders/hd2d_diorama_ground.gdshader))과 굴절·평면 반사 S자 개울([`hd2d_diorama_water.gdshader`](game/assets/shaders/hd2d_diorama_water.gdshader))을 적용했습니다.
- **망원 미니어처 카메라 + Forward+ 고급 조명:** 기본 `FOV 24°`(`20°/24°/28°` 전환), 자동 DoF, `AgX` 톤매퍼, `SSAO + SSIL`, 대각선 `VolumetricFog` 황금빛 빛줄기, 3종 시간대(맑은 오후 / 옥토패스 황혼 / 등불 심야)를 모두 켠 상태에서 **RTX 3060 `1280×720` 평균 `294.9 FPS` (`3.39ms`, `p95 = 236.7 FPS`)**를 실측했습니다.

### ② 사용자 제작 9종 원본 캐릭터 무손실 통합 (`roster_v2/`) & 5종 직업 150프레임 전신 모션 (`classes/`)
- **9종 원본 무손실 로스터 (`game/assets/sprites/roster_v2/`):** `art_src/characters/`의 9종 투명 PNG 원본(`holy_knight`, `priest`, `archer`, `fire_wizard`, `flame_rogue`, `axe_warrior`, `fox_enchanter`, `lunar_striker`, `shadow_witch`)을 SDXL 재그리기 없이 위상 정렬 `Nearest` 리샘플링으로 `256×256`(발바닥 `y=244`, 1px 외곽선 평탄 법선 보호 `base_normal.png`) 정규화하여 디오라마 위에서 실시간 전환·보행 검증할 수 있습니다.
- **기본 5종 직업 30f 전신 스트립 (`game/assets/sprites/classes/`):** `paladin`, `priest`, `archer`, `fire_elementalist`, `flame_rogue` 5종 모두 5클립(`idle 6f`, `walk 6f`, `attack_1 6f`, `dash 4f`, `skill_q 8f`) 총 **150프레임 가로 스트립(25개) + 탄젠트 공간 노멀맵(25개)**을 무손실 임포트하고, 3단계 우선순위(`FullSheetAnims` → `PartRig` → `LegacySheet`)로 자동 구동합니다.

### ③ 방사형 스킬트리 C# 코어 & UI (`game/src/Skills/`, `game/scenes/ui/skill_tree_overlay.tscn`)
- 데이터(`SkillNodeData`, `SkillTreeData`) · 빌드 상태(`SkillBuildState`, 3프리셋) · 평가/컴파일러(`SkillTreeEvaluator`, `SkillCompiler`) 3계층 순수 C# 아키텍처.
- 중앙 `core_oath` 기점 14개 노드·초기 15 SP 스타터 트리, 배타 진화(`ExclusiveGroupId`), 태그 변이(`MutatedTags`: 예 — 일식 참격파의 `[Projectile]` 주입 및 투사체 시너지), 계열 경계 OR 융합 노드, 고아 방지 환불 검증(`T1~T5` 단위 테스트 전원 통과).

### ④ 동심원 3링 자유 개척 월드 · 탑승형 이동수단 · 전이석 (`game/scenes/world/world_root.tscn`)
- **메인 스토리·강제 튜토리얼·최종보스 없는 자유 개척 구조:** `Ring 0 중앙 대도시`(세계수 광장·오목한 2단 수반 돌 분수대·모험가 길드·여행자 상점·대장간·4방위 이동수단, 흔적 100%) → `Ring 1 동부 개척지`(가로등 역마차·풍차·파란 전이석·세계의 경계 석비, 흔적 65%→25%) → `Ring 2+ 북부 미개척 협곡`(절벽 케이블카·짙은 미개척 안개·최심부 전이석 제단, 흔적 20%→0%)을 단조 증가 위험도/흔적 소멸 그래프로 구축했습니다.
- **3D 탑승 연출 & 전이석 안개 해제:** 동문 앞 가로등 역마차와 북쪽 절벽 케이블카의 실제 3D 출발·도착 연출을 지원하며, 북부 미개척 협곡 제단에 최초의 전이석을 설치하면 석비 상승 + 하늘 빛기둥 + 1.2초 미개척 안개 해제 + `[M]` 동심원 탐험 지도 개방 및 대도시 즉시 귀환이 활성화됩니다.

### ⑤ 모험가 길드 · 18단계 모험가 등급(`E-`~`S+`) · `0G` 부산물 경제 · 지역별 월드 보스
- **`Lv / EXP` 전면 제거 → 18단계 모험가 등급 (`AdventurerRankCatalog.cs`):** `E, D, C, B, A, S × (-, 일반, +)` 총 18단계(`RankIndex 0..17`, 기여도 `0 ~ 11,500`)로 플레이어 성장을 전면 대체했습니다. 등급 상승 시 황금 승급 배너 + 파티클과 함께 상점 할인(`0% ~ 30%`), 의뢰 골드 보너스(`+0% ~ +50%`), 대장간 기본 단조(`[E]`) → 동부 월드 보스 토벌 의뢰(`[E+]`) → 북부 협곡 의뢰·보스 희귀 소재 단조(`[D-]`)가 단계적으로 해금됩니다.
- **`0G` 몬스터·월드 보스 부산물 경제 (`QuestCatalog.cs`):** 모든 일반 몬스터와 지역 월드 보스는 직접 골드(`0G`)를 드롭하지 않고 순수 부산물(`슬라임 젤`, `야수 가죽`, `거친 뿔 조각`, `군주의 황금 엄니`, `고대 룬 핵심`, `석재`)만 드롭합니다. 모험가 길드 게시판(반복 납품 2종 + 등급 잠금 의뢰 3종) 및 NPC 단편 의뢰 3종(리나·브람·카엘) 완료 시 등급 보너스 골드와 기여도를 획득합니다.
- **지역별 월드 보스 2종 & 시각적 경직(CC) (`WorldBossUnit.cs`, `CrowdControlState.cs`):** 동부 `대지 뿔멧돼지 군주`(`192×192`, 돌진/지면 강타 텔레그래프)와 북부 `고대 이끼 룬 수호자`(`192×192`, 룬 노바/3연 룬 기둥)를 배치했습니다. `[경직]` 글자 팝업을 0건으로 유지하며 브레이크 게이지 달성 시 `2.5s` 시각 경직 CC(몸체 틸트·진동·황금 틴트·회전 픽셀 별 아이콘·`1.5x` 피해)를 발동합니다.

### ⑥ 실시간 `ENetMultiplayerPeer` 2~4인 파티 멀티플레이 & 원자적 세이브 v2 (`[P]`)
- **호스트 방 개설 & LAN 6자리 초대 코드 자동 탐색:** `ENetMultiplayerPeer.CreateServer(24560, maxClients: 3)`로 최대 4인 방을 열고 `LanRoomBeacon`(UDP `:24561`)으로 6자리 초대 코드만으로 IP 미입력 자동 탐색 접속(`237ms`) 또는 직접 `IP:포트` 접속을 지원합니다.
- **실시간 20Hz HD-2D 동기화 & 호스트 권한 협동 전투/개척:** `RemotePartyAvatar`가 로컬과 동일한 `ClassAnimManifestLoader` + `hd2d_pixel_sprite.gdshader` + `_normal.png`로 원격 파티원을 렌더링(위치 오차 `0.004m`)하고, 스킬 VFX 릴레이(`PlayRemoteSkillVfx`), 호스트 권한 보스 협동 브레이크/처치 및 `0G` 부산물 공정 분배, `Personal`(게스트 거부) vs `Party`(게스트 전이석 동시 개방·빛기둥·안개 해제·지도 동기화)를 실시간 동기화합니다.
- **원자적 로컬 JSON 세이브 v2 & 게스트 세이브 격리:** `HostWorldSaveService`가 `.tmp → 파싱 검증 → 원자적 교체`로 `user://saves/host_world_slot1.json`(`SchemaVersion = 2`, 구버전 v1 자동 마이그레이션)을 저장합니다. 게스트 참가 중에는 `IsGuestSession` 가드로 게스트 로컬 세이브 덮어쓰기를 전면 차단(SHA-256 무변경 검증)하고 퇴장 시 `OfflineMultiplayerPeer`로 안전 복귀합니다.
- **검증 결과:** `dotnet build --no-incremental` **0 경고 / 0 오류**, 단위 테스트 **`T1~T5` & `W_T1~W_T13` 전원 PASS**, 실제 2프로세스 Forward+ E2E 6단계 전원 통과(양측 stderr 0 bytes, 2P 동시 **평균 `206.5 FPS`**).

---

## 4. 빠른 실행 및 조작 가이드

### C# 빌드 및 라이브 2P ENet E2E 실행
```powershell
# C# 프로젝트 빌드
dotnet build d:/Fronteris/game/Fronteris.csproj

# 로컬 2프로세스(Host + Guest) 실시간 ENet E2E 검증 실행
powershell -NoProfile -ExecutionPolicy Bypass -File d:/Fronteris/tools/run_live_2p_coop_e2e.ps1
```

### 주요 씬 목록
| 씬 경로 (`game/` 기준) | 용도 |
| :--- | :--- |
| `scenes/opening_screen.tscn` | 메인 진입점 — 밝은/어두운 일식 침식 디졸브 오프닝 |
| `scenes/world/world_root.tscn` | **메인 플레이 버티컬 슬라이스** — 동심원 3링 월드, 모험가 길드(18단계 등급·`0G` 경제), 월드 보스 2종, 실시간 ENet 2~4인 멀티플레이 |
| `scenes/hd2d_diorama_benchmark.tscn` | 정통 HD-2D 20m×20m 디오라마 벤치마크 + 9종 원본 캐릭터 체험 |
| `scenes/hd2d_lookdev.tscn` | 5종 직업 전투·스킬트리(`K`)·허수아비·환경 룩뎁 테스트 |
| `scenes/smoke_test.tscn` | 초기 Godot 4.8 .NET / 픽셀 필터 / 그림자 스모크 테스트 |

### 주요 조작키
| 환경 | 단축키 | 동작 |
| :--- | :--- | :--- |
| **공통 이동** | `W` `A` `S` `D` / 방향키, `Shift` | 이동 / 달리기 (`hd2d_lookdev`·월드에서는 `Space` 점프) |
| **시간대 / 카메라 / HUD** | `1` `2` `3` · `L` · `H` | 시간대 전환 (맑은 오후 / 옥토패스 황혼 / 등불 심야) · 등불 토글 · HUD 숨기기 |
| **디오라마 벤치마크** | `F1` `F2` `F3` · `Tab`, `[` `]`, `4~9` | 망원 FOV (`20°/24°/28°`) · 사용자 제작 9종 원본 캐릭터 전환 |
| **전투 & 직업 (월드/룩뎁)** | `J` / `Q` / `E` / `R` · `6~0` | 기본 2타 콤보 / 주력 스킬 / 대시 / 방어 스킬 · 기본 5종 직업 전환 |
| **개척 · 길드 · 멀티플레이** | `F` · `K` · `M` · `T` · `P` · `F5` / `F9` | 상호작용(역마차/케이블카/전이석/길드 게시판/상점/대장간) · 스킬트리 · 동심원 지도 · 의뢰 트래커 · 호스트 월드/ENet 파티 · 수동 저장/불러오기 |

> **에셋 교체·재생성 가이드:** 몬스터·월드 보스·NPC·배경·VFX·디오라마 3D `.glb`·9종 캐릭터를 직접 제작한 파일로 덮어쓰는 방법과 CLI 명령은 [`ASSET_SWAP_GUIDE.md`](ASSET_SWAP_GUIDE.md)를 참고하세요. 오픈소스 VFX 라이선스 전문은 [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md)에 수록되어 있습니다.

---

## 5. 처음부터 지금까지의 개발 여정 (상세 타임라인)

아래는 프로젝트 폴더 구조 설계부터 최신 실시간 ENet 2~4인 멀티플레이 2프로세스 E2E 달성까지, 실제 진행 순서·발생한 시행착오·원인 진단·해결 과정을 빠짐없이 정리한 전체 개발 로그입니다.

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

### Phase 4. 방사형 스킬트리 C# 코어 & 필드 스킬 시전 연동 (`2026-12-28`, `319c688`)
- **3계층 순수 C# 설계 (`src/Skills/`):** `SkillNodeData`/`SkillTreeData`(정의) · `SkillBuildState`(투자/3프리셋) · `SkillTreeEvaluator`/`SkillCompiler`(규칙 검증 및 런타임 스펙 산출)로 분리하고, 중앙 `core_oath` 기점 14개 노드·초기 15 SP 스타터 트리를 구성했습니다.
- **복합 시너지 검증:** 상호 배타 진화(`atk_evo_crimson` vs `atk_evo_crescent`), 진화에 의한 `[Projectile]`/`[Flame]` 태그 변이(`MutatedTags`) 및 멀티 투사체 패시브 자동 연동, OR 조건 경계 융합 노드(`bridge_cyclone_dash`), 선행 조건 보호 환불 로직을 구현하고 `T1~T5` 단위 테스트 전원 통과를 확인했습니다.
- **방사형 UI & 필드 타격:** `K` 키로 여는 `skill_tree_overlay.tscn`(`RadialSkillGraphCanvas.cs`)과 `Hd2dSkillCaster.cs` / `SkillTargetDummy.cs`를 연결해 스킬트리 투자 결과가 필드 `Q`/`E`/`R` 시전 수치와 연출에 즉시 반영되게 했습니다.

### Phase 5. 기본 5종 캐릭터 1차 투입 → 고밀도 신버전 교체 & 파츠 리그 구축 (`2026-12-28`, `319c688` → `88f1a5b`)
- **1차 투입 & 원본 이관 (`319c688`):** 다운로드 폴더의 5종 원본(`holy knight`→성기사, `mage`→사제, `archer`→아처, `fire Wizard`→불의 정령술사, `rogue`→도적)을 4변 외곽 연결 BFS 누끼로 내부 외곽선을 100% 보존해 4×4 시트(`sheet.png`)로 구축하고, 원본 파일을 `art_src/characters/`로 체계적으로 이관했습니다.
- **신버전 고밀도 교체 & 파츠 리그 (`88f1a5b`):** 한층 정교해진 신버전 5종(아호게 성기사, 구릿빛 아처, 미소 짓는 불정령술사, 벚꽃 의상·분홍 카타나 여우불 도적, 고밀도 사제)을 시각 검증 후 `128×128`(발바닥 `y=118`) 규격으로 통일하고, 신장이 유독 컸던 도적 비율을 5종 균형에 맞춰 정규화했습니다. 동시에 `body`/`weapon_main`/`weapon_sub` 파츠 분리와 `SubViewport` 기반 `Hd2dPixelCharacterRig`(`PartRig`)를 도입했습니다.

### Phase 6. 전신 다중 모션 플레이어(`anims/`) & 로컬 RTX 3060 ComfyUI/SDXL 환경 구축 (`2026-12-28`, `5eda9dd`)
- **3단계 자동 폴백 플레이어:** `ClassAnimManifest.cs` + `CharacterAnimPlayer.cs`를 구축해 `anims/anims.json` 전신 스트립(`FullSheetAnims`) → `PartRig` → `LegacySheet` 순으로 자동 전환되고, 60fps 연속 스케일 보간 없이 `anims.json`의 계단식 정수 프레임·2타 콤보 입력 버퍼·`hitFrames` 타격 이벤트로 동작하게 했습니다.
- **로컬 ComfyUI `.venv` 복구 & 모델 5종 연동:** ComfyUI Desktop 본체(`v0.16.4`)와 시스템 Python 3.11을 건드리지 않고 `C:\Users\yt\ComfyUI\.venv`(Python 3.12 + `torch 2.10.0+cu130`)를 독립 복구해 CUDA 동작을 검증했습니다. `ComfyUI_IPAdapter_plus` 중복 로드를 정리하고, `E:\ComfyUI_Models\`에 SDXL 필수 모델 5종(`animagine-xl-3.1`, `pixel-art-xl`, `CLIP-ViT-H-14`, `ip-adapter-plus_sdxl_vit-h`, `xinsir-controlnet-openpose-sdxl-1.0`)을 연동했습니다.
- **VRAM 안전 실행 표준화:** RTX 3060 12GB에서 OOM 없이 안정 구동하는 `tools/start_comfy_rtx3060.ps1`(`--disable-dynamic-vram --lowvram --reserve-vram 1.5`, `batch_size=1`, 6프레임마다 5초 쿨다운, GPU `>= 78°C` 안전 중단, 생성 직후 서버 종료 후 Godot 실행) 원칙을 확립했습니다.

### Phase 7. 성기사(`paladin`) 2장 게이트 → 22f 파일럿 → 4대 폴리싱 30프레임 완성 (`2026-12-29`, `8912986`)
- **배경 오염 차단 & 22f 파일럿:** `IPAdapterAdvanced.attn_mask` 대신 순수 `#00FF00` 초록 배경 참조본과 Animagine-XL 3.1 Danbooru 태그로 전환해 동적 모션 실루엣 잘림을 해결했습니다. `postprocess_sdxl_frame.py`에 4변 외곽 BFS + 닫힌 내부 크로마키 포켓 제거 + 1px Despill + `base.png` 팔레트 고정을 결합해 22프레임(`idle 6f`, `walk 6f`, `attack_1 6f`, `dash 4f`, 소요 `819s`, 피크 `70.6°C`)을 생성하고 `anims/` 핫스왑을 실증했습니다.
- **4대 폴리싱으로 30f 완성:** 파일럿 쇼케이스 검수에서 드러난 4가지 과제를 모두 해결했습니다.
  1. **보일링 100% 제거 (`stabilize_sprite_frames.py`):** 앵커 기반 Head-Lock으로 `idle` (`49.38% → 0.00%`) · `walk` (`75.75% → 0.00%`) 얼굴·방패 떨림을 제거.
  2. **황혼 백화 방지 & 외곽선 보호 (`hd2d_pixel_sprite.gdshader`):** 하이라이트 Soft-Knee 클램프, 1px 어두운 외곽선 조명 감쇠 보호, 발밑 `32×16` 도트 접촉 그림자 추가.
  3. **`attack_1 [4/6]` 튐 교정:** 확대·명도 튐이 있던 4번 프레임을 일관된 비율·톤으로 재정비.
  4. **`skill_q` 360° 회전베기 8f 신설:** `hitFrames=[2, 4, 6]` 다단 회전베기 전용 스트립 추가로 총 30프레임 풀세트 확립.

### Phase 8. HD-2D 환경 5단계 · 최소 스토리 반개방형 초반 월드 버티컬 슬라이스 (`2026-12-29`, `43bd488`)
- **환경 5단계 공통 파이프라인:** `hd2d_ground_blend.gdshader`(4레이어 픽셀 디더 바닥), `hd2d_pixel_foliage.gdshader`(8fps 스웨이 픽셀 풀), `generate_sprite_normals.py`(성기사 5종 `_normal.png` 자동 생성 및 1px 외곽선 평탄 보호), `hd2d_pixel_water.gdshader`(파문·반사 수면), 굴뚝 연기·부유 먼지 `GPUParticles3D`를 `hd2d_lookdev.tscn`과 초반 3맵에 동시 적용했습니다.
- **플레이어 주도형 월드 구축:** 강제 대사·선형 퀘스트 벽 대신 꺼진 모닥불·비어 있는 거점 터·채집물·봉인된 포탈 같은 환경 단서 중심으로 `01_tutorial_glade` ↔ `02_starter_town` ↔ `03_frontier_plains`와 9노드 월드 그래프(`WorldGraphData`), 영구 상태(`WorldProgressState`), 3단계 핫스왑 비주얼(`WorldSpriteVisual`), `ASSET_SWAP_GUIDE.md`를 완성했습니다.

### Phase 9. V2 전면 개편(`patch-gg/pixelfx` 통합) → V3 5대 엔진 청소 (`2026-12-29`, `43bd488`)
- **V2 근본 버그 진단 & `pixelfx` 통합:**
  - *평지 발밑 푸른 물웅덩이 버그:* `paladin/anims/walk.png` 하단에 SDXL 바닥 그림자가 밝은 청색으로 양자화된 684픽셀 잔여물이 구워져 있던 직접 원인을 찾아 완전 제거하고 `walk_normal.png`를 재생성했습니다.
  - *가짜 야간 조명 수정:* `Night` 프리셋의 과도한 하늘 환경광과 넓은 가로등 반경을 재조정해 깊은 심야 대비와 `_normal.png` 입체 음영을 확립했습니다.
  - *`patch-gg/pixelfx` 통합:* `tools/vendor/pixelfx/`에 격리 클론(비-MIT 폰트 `gallery/fonts/` 완전 배제, `THIRD_PARTY_NOTICES.md` 기록) 후 `extract_pixelfx_vfx.py`로 13종 전투·환경 도트 VFX 시트를 추출·연동했습니다.
- **V3 5대 엔진 청소:** 거대 불투명 연기 80% 축소·반투명화(`alpha <= 0.30`), `CarvedBasinTerrain` + `CurvedWaterMesh` 투과 수면 및 프레넬 반사 캡(`0.14~0.35`), 3맵 지형 높낮이·경사 램프 정비, 바닥 디더링 완화, DoF·전투 VFX·UI 겹침 정밀 청소를 완료했습니다.

### Phase 10. 범용 클래스 파이프라인 확립 & 5종 기본 직업(150f + 노멀맵 25종) 전원 완성 (`2026-12-30`, `708e237` → `fc7f3a9` → `4fe2b5e`)
- **범용 파이프라인 & `flame_rogue` 30f (`708e237`):** `class_sprite_configs.json`, `gen_class_comfy_inputs.py`, `run_comfy_class_batch.py`, `record_class_showcase.gd`로 `--class <id>` 자동화를 범용화하고 벚꽃 카타나 여우불 도적 30f + `_normal.png` 5종을 완성했습니다.
- **`archer` 30f 마젠타 크로마키 실증 & `archer_polish` (`fc7f3a9`):** 숲녹색 후드 보호용 최초 마젠타(`#FF00FF`) 크로마키(라운드트립 100.0% 무손실)를 성공시킨 뒤, 쇼케이스 육안 검수에서 잡힌 4대 결함(웅크림 축소 팝·활 실종, `walk` 종종걸음 보폭·분홍 바닥 그림자, 형광 막대 화살·`10000` 팝업 겹침·HUD `[Q] 회전베기` 오표기, 대시 급종료·거대 먼지 구름)을 전면 보정(`H_idle=82px` 직립 신장 잠금, 접촉 보폭 `3.92×` 확장, 직업별 HUD 스킬명 분리)했습니다.
- **시각적 경직(CC) & IP-Adapter 디자인 고정 업그레이드 → `fire_elementalist_polish` & `priest` 30f (`4fe2b5e`):**
  - `IPAdapterAdvanced`를 `embeds_scaling="K+V w/ C penalty"`, `weight=0.83~0.87`, `end_at=0.86~0.90` + 불변 외형 앵커(`immutable_identity_anchor`) + 3/4 전면 시점 OpenPose로 업그레이드하여 `fire_elementalist` 30f 재정비와 마지막 기본 직업 `priest` 30f + 성광 심판 VFX 연동을 완결(**기본 5종 전원 `FullSheetAnims + NormalMap=true`, 총 150프레임**).
  - 데미지 팝업 `[경직]` 텍스트를 전면 제거하고 `CrowdControlState` 기반 시각 경직 CC 시스템을 전 직업·전 맵에 공용화했습니다.

### Phase 11. 정통 HD-2D 20m × 20m 디오라마 벤치마크 & 9종 원본 캐릭터 무손실 통합 (`2026-12-30`, `4121aaf`, `98cc50a`)
- **Blender 5.3.1 21종 `.glb` & 차분한 픽셀 PBR 52장:** 2층 목골 선술집·슬레이트 기와 길드 홀·줄무늬 천막 베이커리·아치형 돌다리·7단 돌계단·입체 다층 수목·절벽·생활 프롭 21종(씬 61인스턴스)과 외부 `.tres` 19종으로 기준 화면(`hd2d_diorama_benchmark.tscn`)을 독립 구축했습니다.
- **9종 사용자 원본 캐릭터 0% 훼손 배치 (`roster_v2/`):** 기존 5종 + 신규 4종(`axe_warrior`, `fox_enchanter`, `lunar_striker`, `shadow_witch`)을 SDXL 재그리기 없이 위상 정렬 `Nearest` 정규화 및 1px 외곽선 평탄 법선 보호 노멀맵으로 통합했습니다.
- **Forward+ 정밀 디버깅 & 경량 저장소 정리 (`98cc50a`):** Blender 오픈 그리드 `-Y` 법선 반전 수정, 전경 수면 보케 점 제거, 7단 돌계단 32° 매끄러운 램프 콜라이더 적용으로 **RTX 3060 `1280×720` 평균 `294.9 FPS`**를 달성하고, 재생성 가능한 `art_src/comfy_inputs/`를 `.gitignore`에 추가해 저장소를 경량화했습니다.

### Phase 12. 동심원 3링 자유 개척 월드 · 탑승형 이동수단 · 전이석 버티컬 슬라이스 (`2026-12-30`, `41f411e`)
- **동심원 3링 월드 재편 (`WorldGraphData.CreateConcentricFrontier`, `FrontierMapAssembler.cs`):** 강제 튜토리얼 맵을 없애고 `Ring 0 중앙 대도시`(세계수·상점·대장간·4방위 교통, 흔적 100%) → `Ring 1 동부 개척지`(가로등 역마차·풍차·파란 전이석·세계의 경계 석비, 흔적 65%→25%) → `Ring 2+ 북부 미개척 협곡`(절벽 케이블카·짙은 미개척 안개·최심부 제단, 흔적 20%→0%)을 Blender 5.3.1 3D 지형·랜드마크 `.glb`로 구축했습니다.
- **3D 탑승 이동 & 최초의 전이석 연출 (`MapTransportStation.cs`, `WaystoneNode.cs`):** 가로등 역마차·절벽 케이블카 3D 이동 애니메이션, `WaystoneUnlockScope`(개인/파티/길드/서버), 최초의 전이석 설치 시 석비 상승 + 하늘 빛기둥 + 1.2초 미개척 안개 해제 + `[M]` 동심원 지도 귀환을 완성하고 `W_T7~W_T8` 및 `V1~V6` 스틸·30fps 녹화로 검증했습니다.

### Phase 13. 모험가 길드 · 지역별 월드 보스 2종 · 원자적 호스트 세이브 & 디오라마 4대 카메라/연출 보정 (`2026-12-30`, `d0adb89`)
- **개인 + 파티 자유 개척 정체성 확립:** 메인 스토리·최종보스 대신 `중앙 대도시` **모험가 길드 회관 & 의뢰 게시판**(`GuildBoardInteractable.cs`, `GuildQuestOverlay.cs`, `QuestTrackerHud.cs`)과 NPC 단편 의뢰(리나·브람·카엘)를 중심으로 재편했습니다.
- **지역별 월드 보스 2종 (`WorldBossUnit.cs`, `BossHudBar.cs`):** 동부 `대지 뿔멧돼지 군주`와 북부 `고대 이끼 룬 수호자`(`192×192` 외부 핫스왑 스프라이트 + `_normal.png`, `ASSET_SWAP_GUIDE.md` 반영)를 구현해 텔레그래프·`2.5s` 브레이크 시각 경직 CC·희귀 소재 드롭을 검증했습니다.
- **원자적 로컬 JSON 세이브 & `[P]` 호스트 세션:** `HostWorldSaveService.cs`(`.tmp → 검증 → 교체`)와 `HostSessionOverlay.cs`(`F5`/`F9`, 6자리 초대 코드, `Personal`/`Party` 전이석 개방 방식)를 구축하고, 케이블카 개방 시야 카메라·황혼 연무 반감·동문 가로등 연장 도로·세계수 오라 슬림화를 반영했습니다.

### Phase 14. 18단계 모험가 등급(`E-`~`S+`) · `0G` 길드 부산물 경제 · 분수대 수면/역마차 시야/보스 팝업 보정 (`2026-12-31`, `d0adb89`)
- **`Lv / EXP` 완전 제거 & 18단계 등급 체계 (`AdventurerRankCatalog.cs`):** 기존 플레이어 레벨/경험치를 전면 삭제하고 `E-`~`S+` 18단계 모험가 등급, 상점 할인(`0~30%`), 의뢰 골드 보너스(`+0~+50%`), 대장간·보스 토벌 의뢰 단계 해금, 황금 승급 배너 + 파티클, 세이브 스키마 v2(구버전 v1 자동 마이그레이션)를 구현했습니다.
- **`0G` 몬스터 부산물 경제:** 일반 몹·월드 보스 직접 골드를 `0G`로 전환하고, 길드 반복 부산물 납품 2종 + 등급 잠금 의뢰 3종 + NPC 의뢰 3종(총 8종) 순환 구조를 확립했습니다(`W_T9~W_T11` 통과).
- **디오라마 3대 비주얼 보정:** 솔리드 원기둥 안에 묻혀 있던 `prop_stone_fountain.glb`를 오목한 2단 석조 수반으로 재조형해 `hd2d_fountain_water.gdshader` 푸른 픽셀 수면·10줄기 낙수·10fps 물보라 파티클을 복구하고, 동문 역마차 가림 주점을 가도 북측으로 재배치하며, 보스 부산물 팝업 Y 오프셋을 분리해 `R1~R5` 및 30fps 쇼케이스로 검증했습니다(중앙 대도시 + 분수대 평균 `209.1 FPS`).

### Phase 15. 실제 `ENetMultiplayerPeer` 2~4인 파티 멀티플레이 & 라이브 2프로세스 E2E 검증 (`2026-12-31`, `b5beba6`)
- **UI 미세 보정 2건 (`N1`):** 보스 처치 3D 부산물 팝업 높이를 `y = 2.95m`로 정밀 보정(타격 숫자·우상단 토스트 양측 비겹침)하고, 길드 게시판 `[D-]` 2줄 보상 카드의 하단 1줄 잘림을 제거했습니다.
- **실전 ENet 네트워킹 스택 구축:** `GodotSharp.dll` 리플렉션으로 `ENetMultiplayerPeer`, `PacketPeerUdp`, `OfflineMultiplayerPeer`, `[Rpc]` 시그니처를 사전 검증한 뒤 `PartyNetworkProtocol.cs`, `LanRoomBeacon.cs`(UDP `:24561`), `ENetPartySessionTransport.cs`, `PartyNetworkManager.cs`, `RemotePartyAvatar.cs`, `PartyHudWidget.cs`, 3모드 `HostSessionOverlay.cs`를 구현했습니다.
- **실제 2프로세스(Host + Guest) Forward+ 라이브 E2E 6단계 전원 통과 (`run_live_2p_coop_e2e.ps1`):**
  1. 6자리 초대 코드(`COOP42`, IP 미입력) UDP LAN 비콘 자동 탐색 합류(`237ms`, `2/4`).
  2. 20Hz 위치/방향/모션/스킬 VFX 동기화(위치 오차 `0.004m`, 원격 HD-2D 아바타 + 이름표 + 좌측 파티 미니 HUD).
  3. 동부 월드 보스 2P 협동 브레이크(양측 동일 HP `390/1200`, `2.5s` 회전 별 아이콘, `[경직]` 0건) 및 양측 `0G` + `군주의 황금 엄니` 공정 분배.
  4. 북부 미개척 협곡 `Personal` 게스트 설치 거절 → `Party` 전환 → 게스트 `[F]` 설치로 양측 동시 빛기둥·1.2초 안개 해제·`[M]` 지도 개방 및 호스트 자동 저장.
  5. 게스트 정상 퇴장 시 Host `1/4`·아바타 `0` 복구 및 `[F9]` 재로드 확인, 게스트 로컬 세이브 SHA-256 전후 100% 무변경 격리 확인.
  6. 2P 동시 Forward+ **평균 `206.5 FPS`**, 양측 stderr **0 bytes**, 단위 테스트 **`T1~T5` & `W_T1~W_T13` 전원 PASS**, `N1~N6` 스틸 및 30fps `20.07s` 라이브 2P 쇼케이스 영상(`coop_enet_multiplayer_showcase.mp4`/`.gif`) 검수 완료.
