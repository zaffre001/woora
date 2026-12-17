# 마스터플랜: Spine과의 기능 차이 일곱 가지 메우기

브랜치 `claude/spine-parity`. 뼈대 커밋 위에서 여섯 작업을 병렬로 만들고, 한곳에 합친 뒤 리뷰한다.

## 지킬 것

1. SPEC.md 1절의 원칙. 특히 0은 원래 그림, 좌표는 그림 픽셀, 결정적, 코어는 `UnityEngine` 없음, 오류는 위치·이유·고칠 방법을 말함.
2. **새 기능을 쓰지 않는 리그는 바이트까지 똑같이 그려진다.**
3. 매 프레임 도는 코드는 메모리를 할당하지 않는다. C# 9, `./skel test`와 Unity 2021.3에서 모두 컴파일된다.
4. 모르는 키, 잘못된 값, 없는 이름은 모두 오류다. 조용히 무시하지 않는다.
5. 주석과 이름은 기존 코드의 말투를 따른다(짧은 영어 주석, 이유만). SPEC은 한국어, 있는 그대로 짧게.

## 작업

| | 작업 | 맡는 파일 | SPEC |
|---|---|---|---|
| A | 동작 겹쳐 재생 + 이벤트 | `Skel.Play.cs` `Rig.Events.cs` `cli/Play.cs` `tests/Play.cs`, `SkelPlayer.cs`의 재생 부분 | 2.6.1, 2.6.2 |
| B | 그리기 순서 | `Rig.Order.cs` `Skel.Order.cs` `cli/Order.cs` `tests/Order.cs`, `SkelPlayer.cs`의 `Arrange` | 2.6.3 |
| C | 충돌 영역과 부착 점 | `Rig.Areas.cs` `Skel.Areas.cs` `cli/Areas.cs` `tests/Areas.cs`, 새 Unity 컴포넌트 | 2.10 |
| D | 스킨에 뼈와 제약 | `Rig.Skins.cs` `Skel.Skins.cs` `cli/Skins.cs` `tests/Wear.cs` | 2.8 |
| E | IK 늘이기 | `Rig.Ik.cs` `Skel.Ik.cs` `cli/Ik.cs` `tests/Stretch.cs` | 2.7 |
| F | 정점별 변형 키 | `Rig.Shapes.cs` `cli/Shapes.cs` `tests/Shapes.cs` | 2.11 |

다른 파일은 꼭 필요한 줄만 고친다. `Skel.Pose`는 D와 E가 함께 건드리므로 서로 떨어진 줄에 짧게 넣는다.

## 형식

### A. 레인과 이벤트
```csharp
skel.Play("walk", 0.2f);                         // 레인 0. 지금과 같다
skel.Play("wave", 0.2f, lane: 1);                // 위 레인. wave가 트랙을 가진 채널만 덮는다
skel.Play("breathe", 0.2f, lane: 2, add: true);  // 덮지 않고 더한다
skel.Strength(1, 0.5f);                          // 레인의 세기 0~1
skel.Stop(1, 0.3f);                              // 서서히 뺀다
skel.Event += e => ...                           // e.Name, e.Clip, e.Lane, e.Time, e.Number, e.Text
skel.Ended += (clip, lane) => ...                // 반복하지 않는 동작이 끝났을 때 한 번
```
- 레인 안에서 채널마다 `아래 값 × (1 − 덮는 몫) + Σ 몫 × 값`. 몫은 레인의 세기 × 그 채널을 가진 Voice들의 Weight.
- 컨트롤도 같은 규칙. 바람도 같은 규칙으로 덮거나 더한다. `Set()`은 모든 레인 위에 더한다.
- 이벤트는 `"events": { "step": [0.35, 0.85], "hit": [[0.4, 12], [0.9, "heavy"]] }`. `Update`가 그 시각을 지날 때 한 번씩, 시간 순서대로, 자세 계산이 끝난 뒤에 알린다. 듣는 쪽에서 `Play`를 불러도 안전해야 한다. `Settle`과 사라지는 중인 동작은 알리지 않는다.
- 명령: 그리는 명령에 `--over wave,nod:add`. `trace`와 `info`에 이벤트를 낸다.

### B. 그리기 순서
동작에 `"order": [[0.4, { "arm R": { "behind": "body" } }], [1.2, {}]]`. 키 하나가 그 순간부터의 순서 전체를 말한다(리그 순서에서 적힌 차례로 옮긴다). `behind`나 `front` 하나. `{}`는 원래 순서. 반복 동작은 첫 키 앞에서 마지막 키를 쓰고, 반복하지 않으면 원래 순서다. 가장 위 레인에서 `order`가 있고 Weight가 0.5 이상인 Voice가 정한다.

### C. 영역과 점
```jsonc
"areas": { "head": { "bind": "head", "ellipse": [x, y, rx, ry] }, "belly": { "bind": {...레이어의 bind와 같음...}, "polygon": [[x, y], ...], "depth": 0 } },
"points": { "hand": { "bone": "lower", "at": [x, y], "angle": 0, "depth": 0 } }
```
`skel.Area("head")` 다각형, `skel.Hit(x, y)` 맨 위(나중에 적은 것) 영역 이름이나 null, `skel.Point("hand", out x, out y, out angle)`. 영역과 점은 레이어처럼 뼈와 이름이 겹쳐도 되지만 서로는 안 된다. Unity: `player.Hit(world)`, 점을 따라가는 `SkelPoint`, `PolygonCollider2D`를 맞추는 `SkelArea`.

### D. 스킨의 뼈와 제약
옵션에 `"with": ["cape", "capeHelper", "heelR"]`. 뼈, 보조 관절, 사슬, IK 이름. 어느 옵션에든 `with`로 적힌 것은 그 옵션을 입었을 때만 움직인다. 꺼진 뼈는 자손까지 부모에 그대로 붙어 있고(자기 채널 무시), 꺼진 사슬은 물리를 계산하지 않고, 꺼진 IK는 팔다리를 돌리지 않는다. 켜질 때는 그 자리에서 멈춘 상태로 시작해 튀지 않는다.

### E. IK 늘이기
`"stretch": 0.3`은 목표가 멀면 30%까지 길어진다는 뜻. 기본 0. 뼈 방향으로만 늘고, 마지막 뼈에 달린 손이나 발은 늘거나 기울지 않는다. 한 뼈 팔다리도 된다. 닿는 범위 안에서는 지금과 똑같다. `soft`와 함께 쓰면 멈칫하거나 튀지 않고 이어진다.

### F. 정점별 변형 키
```jsonc
"shapes": {
  "pout": { "layers": ["face"], "points": [[x, y, dx, dy], ...], "radius": 60 },   // 점은 정확히 dx, dy만큼, 둘레는 부드럽게. radius 밖은 그대로
  "dent": { "vertices": { "face": [[x, y, dx, dy], ...] } }                          // 그 자리에서 가장 가까운 메시 정점 하나만
}
```
워프처럼 이름이 채널이고 0이 원래 그림, 1이 적은 모양이다. 동작의 `keys`로 시간마다 움직인다. 워프와 같은 자리(volume 밀림보다 먼저)에서 더한다.

## 순서

1. 뼈대(이 커밋): 재생 상태를 `Voice` 목록으로 바꾸고, 기능마다 빈 파일과 연결 지점을 둔다.
2. A~F 병렬. 각자 `parity/<글자>` 브랜치에 커밋 하나.
3. 합치기: E, D, F, C, B, A 순서. 합칠 때마다 전체 테스트와 비교.
4. 기능을 만들지 않은 에이전트가 리뷰하고, 찾은 문제를 고친다.
5. 일곱 기능을 함께 쓰는 예제, SPEC 정리, 전체 검증. 이 문서는 지운다.
