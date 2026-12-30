# Fronteris 에셋 핫스왑 안내서 (`ASSET_SWAP_GUIDE.md`)

> 이 문서는 **몬스터 · NPC · 배경 바닥 타일 · 나무/식생 · 프롭 · `pixelfx` 전투/환경 VFX** 이미지를 직접 제작한 PNG로 교체할 때, **코드나 씬 구조를 수정하지 않고 즉시 반영(Hot-Swap)**하는 표준 경로와 규격을 정리한 가이드입니다.

---

## 1. 핵심 설계 원칙

1. **비주얼·로직 완전 분리:** 모든 몬스터(`FieldMonsterUnit`), NPC(`WorldNpcActor`), 채집물(`HarvestableNode`), 모닥불(`CampfireAnchor`), 거점 시설(`HubBuildSlot`)의 충돌체·히트박스·상호작용 범위(`Area3D`)는 외형 노드(`VisualRoot`)와 분리되어 있습니다. PNG 이미지를 교체해도 접지 위치·충돌·전투 타격이 깨지지 않습니다.
2. **외부 공용 리소스 참조:** 모든 배경 바닥·벽·기와·목재·나무·식생·프롭 텍스처는 `game/assets/textures/env/`에 개별 PNG로 저장되며, `game/assets/materials/env/*.tres` 공용 머티리얼을 통해 **`hd2d_lookdev.tscn`과 초반 3개 맵(`01_tutorial_glade`, `02_starter_town`, `03_frontier_plains`)이 동시에 참조**합니다.
3. **3단계 자동 로드 우선순위 (`WorldSpriteVisual.cs`):** 몬스터와 NPC는 `anims/anims.json` → `base.png (+ base_normal.png + sprite_meta.json)` → 내장 임시 플레이스홀더 순으로 자동 로드됩니다.
4. **`pixelfx` 전투·환경 VFX 데이터 주도 로드 (`PixelfxLibrary.cs`):** `game/assets/vfx/pixelfx/{combat,env}/<key>.png` + `<key>.json`만 교체하거나 `extract_pixelfx_vfx.py`로 팔레트를 재추출하면 코드 수정 없이 즉시 반영됩니다.

---

## 2. 카테고리별 파일 경로 · 픽셀 규격 총람

| 카테고리 | 대상 | 파일 경로 (`d:/Fronteris/` 기준) | 권장 크기 | 타일링 / 기준선 | 임포트 설정 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **몬스터** | 들판 슬라임 (`슬라임 젤` 드롭) | `game/assets/sprites/monsters/plains_slime/base.png` (또는 `anims/`) | `128×128` (`192`/`256` 확장 가능) | 투명, 발바닥 `y=118`, `x=64`, 기본 좌향 | Lossless, `mipmaps=false` |
| **몬스터** | 숲 멧돼지 (`가죽` 드롭) | `game/assets/sprites/monsters/forest_boar/base.png` (또는 `anims/`) | `128×128` | 투명, 발바닥 `y=118`, `x=64`, 기본 좌향 | Lossless, `mipmaps=false` |
| **월드 보스** | 동부 `대지 뿔멧돼지 군주` | `game/assets/sprites/bosses/east_tusk_sovereign/base.png` (+ `base_normal.png`, `sprite_meta.json`, 또는 `anims/`) | `192×192` (`256×256` 확장 가능) | 투명, 발바닥 `y=176`, `x=96`, 기본 좌향, `1px` 외곽선 보호 | Lossless, `Nearest`, `mipmaps=false` |
| **월드 보스** | 북부 `고대 이끼 룬 수호자` | `game/assets/sprites/bosses/north_moss_warden/base.png` (+ `base_normal.png`, `sprite_meta.json`, 또는 `anims/`) | `192×192` (`256×256` 확장 가능) | 투명, 발바닥 `y=176`, `x=96`, 기본 좌향, `1px` 외곽선 보호 | Lossless, `Nearest`, `mipmaps=false` |
| **NPC** | 마을 목수 / 길드 접수원 / 대장장이 / 척후병 | `game/assets/sprites/npcs/town_artisan/base.png` (또는 `anims/`) | `128×128` | 투명, 발바닥 `y=118`, `x=64` | Lossless, `mipmaps=false` |
| **배경 바닥** | 석재 자갈 / 흙길 / 잔디 / 이끼 돌 | `game/assets/textures/env/ground/{stone_cobble,dirt_path,grass_meadow,mossy_stone}.png` | `128×128` | 심리스 타일링 (Seamless) | Lossless, `mipmaps=true` |
| **배경 건축** | 석벽 / 기와 / 회벽 / 목재 | `game/assets/textures/env/arch/{brick_wall,roof_tile,wood_plaster,dark_timber}.png` | `128×128` | 심리스 타일링 (Seamless) | Lossless, `mipmaps=true` |
| **고밀도 나무** | 참나무 / 침엽수 (+ 노멀맵) | `game/assets/textures/env/foliage/{tree_oak,tree_pine}.png` (`*_normal.png`) | `160×224` | 투명, 밑동 하단 중앙 정렬 | Lossless, `mipmaps=false` |
| **식생·지면** | 풀 / 야생화 / 갈대 | `game/assets/textures/env/foliage/{grass_tuft,wildflowers,water_reed}.png` | `64×64` / `64×96` | 투명, 뿌리 하단 정렬 | Lossless, `mipmaps=false` |
| **식생·지면** | 이끼 덤불 / 열매 덤불 | `game/assets/textures/env/foliage/{moss_bush,berry_bush}.png` (`moss_bush_normal.png`) | `96×80` | 투명, 하단 정렬 | Lossless, `mipmaps=false` |
| **식생·지면** | 숲 버섯 / 이끼 바위 / 낙엽 데칼 | `game/assets/textures/env/foliage/{forest_mushrooms,mossy_boulder,fallen_leaves_decal}.png` | `48×48` / `96×72` / `64×64` | 투명 (낙엽은 평면 데칼) | Lossless, `mipmaps=false` |
| **월드 프롭** | 채집 목재 / 석재 / 꺼진 모닥불 / 석비 / 포탈 | `game/assets/sprites/props/{harvest_wood,harvest_stone,campfire_unlit,relic_stele,portal_rune}.png` | `128×128` | 투명, 기준선 `y=118` | Lossless, `mipmaps=false` |
| **거점 시설** | 모닥불 / 훈련 거치대 / 가로등 프리팹 | `game/scenes/world/props/{hub_plaza_campfire,hub_training_rack,hub_plaza_lantern}.tscn` | 프리팹 서브씬 | 원점 `(0,0,0)` 바닥 중심 | 씬 직접 편집/교체 |
| **환경 파티클** | 연기 / 먼지 / 떨어지는 낙엽 | `game/assets/vfx/env/{pixel_smoke,pixel_mote,pixel_leaf}.png` | `32×32` / `16×16` | 투명 도트 입자 | Lossless, `mipmaps=false` |
| **전투 VFX (`pixelfx`)** | 기본 참격 / 회전베기(금·진홍) / 타격 스파크 / 대시 / 성광 가드 / 채집·건설 버스트 / 화염 폭풍·불기둥 / 성광 심판 기둥·태양광 | `game/assets/vfx/pixelfx/combat/{slash_basic_gold,spin_slash_gold,spin_slash_crimson,hit_spark,dash_burst,divine_shield,gather_burst,firestorm_tornado,flame_pillar,holy_judgment_pillar,holy_sunburst}.png` (+ `.json`) | 가로 1줄 스트립 | 메타 JSON의 `frameCount/fps/blendMode` 자동 적용 | Lossless, `mipmaps=false` |
| **상태이상 아이콘** | 경직/기절 머리 위 회전 별 아이콘 | `game/assets/vfx/status/vfx_status_stagger.png` | `288×24` (`48×24` × 6f 가로 스트립) | 투명, 하드 바이너리 알파, `10fps` 루프 | Lossless, `mipmaps=false` |
| **환경 VFX (`pixelfx`)** | 모닥불 불꽃 루프 / 연기 / 유적 포탈 리프트·마법진 / 낙엽 / 반딧불 | `game/assets/vfx/pixelfx/env/{campfire_loop,smoke_plume,portal_rift,portal_rune_circle,falling_leaves_loop,fireflies_loop}.png` (+ `.json`) | 가로 1줄 스트립 | 메타 JSON 자동 적용 | Lossless, `mipmaps=false` |
| **디오라마 3D 모델** | 건물 3채·아치형 돌다리·옹벽/계단·3단 지형·절벽·픽셀 잎 입체 나무 2종·마을 프롭 10종 + **동심원 3링 월드 29종** + **모험가 길드 게시판/문장 아치·월드 보스 경계석·동문 연장 가도 4종** 총 54종 `.glb` | `game/assets/models/diorama/*.glb` | 1:1 월드 미터 UV | 머티리얼 슬롯명(`mat_diorama_*`, `mat_frontier_*`) 자동 외부 바인딩 | glTF 2.0 Binary |
| **디오라마 픽셀 PBR** | 줄눈 대비 32% 완화 자갈·석벽 + 픽셀 잎 클러스터 카드 3종(`leaf_card_*`) + 세계수/전이석/대장간/천막/포션 등 88장 | `game/assets/textures/diorama/*_{albedo,normal,roughness,emission}.png` | `128×128` 심리스/알파컷 | `game/assets/materials/diorama/*.tres` (33종) 자동 참조 | Lossless, `Nearest`, `mipmaps=false` |
| **9종 원본 로스터** | 성기사·사제·아처·불정령술사·여우불도적·쌍도끼전사·구미호·토끼무투가·그림자마녀 | `game/assets/sprites/roster_v2/<char_id>/{base,base_normal}.png` (+ `roster_manifest.json`) | `256×256` 투명 | 발바닥 `y=244`, `x=128`, 1px 외곽선 평탄 법선 보호 | Lossless, `Nearest`, `mipmaps=false` |

---

## 3. 대형 몬스터 규격 확장 (`sprite_meta.json`) · 다중 모션 (`anims/`) · 경직(`stagger`/`hurt`) 핫스왑

- 기본 `128×128`보다 큰 몬스터(`192×192`, `256×256`)는 해당 폴더에 `sprite_meta.json`(`frameWidth`, `frameHeight`, `baselineY`, `pixelSize`, `defaultFacingRight`)을 추가하면 즉시 반영됩니다.
- `<폴더>/anims/anims.json` + 가로 스트립 PNG를 추가하면 정적 `base.png`보다 우선해 계단식 다중 모션이 자동 재생됩니다.
- **경직(CC) 스프라이트 자동 연동 (`WorldSpriteVisual.cs`):** 몬스터 폴더의 `anims/anims.json`에 `"stagger"`(1순위) 또는 `"hurt"`(2순위) 클립을 등록하면, 코드 수정 없이 경직 발동 시 해당 모션 스트립을 자동 재생하고 해제 시 `"idle"`로 복귀합니다. 클립이 없는 `base.png` 몬스터는 몸체 틸트 반동(`16.5°`)·미세 진동(`±0.032m`)·경직 틴트·머리 위 `vfx_status_stagger.png` 아이콘·AI 일시 정지가 자동 적용됩니다.

---

## 4. 교체 후 자동 재생성 · 팔레트 커스터마이징 CLI 명령

### ① 배경 바닥 · 건축 타일 PBR 재생성 (`generate_env_pbr.py`)

```powershell
python d:/Fronteris/tools/generate_env_pbr.py --input-dir d:/Fronteris/game/assets/textures/env/ground
python d:/Fronteris/tools/generate_env_pbr.py --input-dir d:/Fronteris/game/assets/textures/env/arch
```

### ② 캐릭터 · 몬스터 · NPC · 고밀도 나무 노멀맵 재생성 (`generate_sprite_normals.py`)

```powershell
# 성기사 5종 스트립 일괄 재생성 + anims.json 자동 등록
python d:/Fronteris/tools/generate_sprite_normals.py --input d:/Fronteris/game/assets/sprites/classes/paladin/anims --update-manifest

# 몬스터 / NPC / 고밀도 나무·덤불·바위 노멀맵 재생성
python d:/Fronteris/tools/generate_sprite_normals.py --input d:/Fronteris/game/assets/sprites/monsters/plains_slime/base.png
python d:/Fronteris/tools/generate_sprite_normals.py --input d:/Fronteris/game/assets/textures/env/foliage/tree_oak.png
python d:/Fronteris/tools/generate_sprite_normals.py --input d:/Fronteris/game/assets/textures/env/foliage/tree_pine.png
```

### ③ `patch-gg/pixelfx` VFX 시트 일괄 추출 및 팔레트 재추출 (`extract_pixelfx_vfx.py`)

```powershell
# 전체 13종 전투·환경 VFX 시트 일괄 재추출
python d:/Fronteris/tools/extract_pixelfx_vfx.py

# 특정 이펙트만 원하는 팔레트로 커스텀 재추출 (예: 기본 참격을 푸른 성광 팔레트로 변경)
python d:/Fronteris/tools/extract_pixelfx_vfx.py --only slash_basic_gold --palette "#1a3b7a,#2e68c4,#58a8f2,#a8dcff,#e6f6ff,#ffffff"

# 회전베기 진홍 톤 조정
python d:/Fronteris/tools/extract_pixelfx_vfx.py --only spin_slash_crimson --palette "#5c0e14,#a81c22,#e64224,#ff8438,#ffd272,#ffffff"
```

### ④ HD-2D 디오라마 벤치마크 3D GLB · 픽셀 PBR · 9종 로스터 재생성

```powershell
# 9종 원본 캐릭터 무손실 정규화 + 외곽선 보호 노멀맵 재생성 (art_src/characters/ -> game/assets/sprites/roster_v2/)
python d:/Fronteris/tools/normalize_roster_v2.py

# 디오라마 차분한 픽셀 PBR 52장 & 외부 .tres 머티리얼 재생성
python d:/Fronteris/tools/generate_diorama_pbr.py

# Blender 5.3 헤드리스로 디오라마 3D 조형 .glb 21종 + 동심원 3링 월드 29종 + 길드/보스/연장가도 4종 일괄 재생성
& "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python d:/Fronteris/tools/build_diorama_glbs_blender.py
& "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python d:/Fronteris/tools/build_concentric_world_glbs.py
& "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python d:/Fronteris/tools/build_guild_and_boss_glbs.py

# 지역별 월드 보스 2종 192x192 도트 스프라이트 & 탄젠트 노멀맵 재생성
python d:/Fronteris/tools/generate_world_boss_sprites.py
python d:/Fronteris/tools/generate_sprite_normals.py --input d:/Fronteris/game/assets/sprites/bosses/east_tusk_sovereign/base.png
python d:/Fronteris/tools/generate_sprite_normals.py --input d:/Fronteris/game/assets/sprites/bosses/north_moss_warden/base.png
```
