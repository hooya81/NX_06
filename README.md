# NxUtil_MbomFlow

행렬 정보(txt)로 NX MBOM(어셈블리)을 만들고, 마지막에 NX 를 종료하는 흐름의 도구 모음입니다.
솔루션 : `NxUtil_MbomFlow.sln` (프로젝트 3개)

## 프로젝트 구성
| 프로젝트 | 종류 | 내용 |
|---|---|---|
| `NxUtil_MbomFlow.Core` | dll | 공용 함수 — MBOM 생성(MbomBuilder), 열린 문서 기록(DocWatch) / 조회(DocCount) |
| `NxUtil_MbomFlow.Build` | exe + `NxUtil_MbomFlow_Build.bat` | 인자를 받아 `MbomBuilder.make_mbom()` 호출 |
| `NxUtil_MbomFlow.Close` | exe + `NxUtil_MbomFlow_Close.bat` | `DocCount.get_doc_count()` 로 확인 후 NX 종료 |

빌드하면 각 exe 옆에 `NxUtil_MbomFlow.Core.dll` 과 bat 이 복사됩니다.

## NxUtil_MbomFlow.Core.dll 함수
- `MbomBuilder.make_mbom(ITEM_ID, REV, PATH, NAME)` : `<PATH>\<ITEM_ID>.txt` 를 읽어 `<PATH>\<ITEM_ID>.prt` 생성 (0 = 성공, 1 = 실패)
  - txt 한 줄 : `prt 경로 [TAB] (사용 안 함) [TAB] NX 행렬 16개(mm)` — 0~2 X축, 4~6 Y축, 8~10 Z축, 위치 12~14 (또는 3·7·11)
- `DocCount.get_doc_count(pid)` : NX 에 파이프로 물어봐 열린 문서 수 반환 (2초 안에 응답 없으면 -1)
- `DocCount.get_doc_list(pid)` : 열린 문서 경로 목록
- `DocWatch.Startup()` : NX 시작 시 자동 호출 — 열린 문서 목록을 메모리에 들고, 파이프(`NxUtil_MbomFlow_<PID>`)로 물어보면 답함 (파일 기록 없음)

## 사용법
- `NxUtil_MbomFlow_Build.bat <ITEM_ID> <REV> <PATH> <NAME>`
- `NxUtil_MbomFlow_Close.bat 0` : 열린 문서를 저장하지 않고 NX 종료
- `NxUtil_MbomFlow_Close.bat 1` : 열린 문서가 있으면 건너뜀, 없으면 종료

## NX 에 Core dll 설치 (close 의 열린 문서 확인용)
1. 폴더 생성 : 예) `C:\NX_CUSTOM\startup`
2. 빌드된 `NxUtil_MbomFlow.Core.dll` 을 위 `startup` 폴더에 복사 (예전 `NxPartWatch.dll` 이 있으면 삭제)
3. 환경변수 `UGII_USER_DIR = C:\NX_CUSTOM` 설정 (이미 쓰는 사용자 폴더가 있으면 그 폴더의 `startup` 에 복사)
4. NX 재시작 후 파트를 연 상태에서 `NxUtil_MbomFlow_Close.bat 1` 실행 → 열린 문서 경로가 출력되면 정상

## 이전 이름
| 이전 | 현재 |
|---|---|
| NxPartWatch (PartWatch, AsmBuilder.make_asm) | NxUtil_MbomFlow.Core (DocWatch, MbomBuilder.make_mbom) |
| NxAsmBuild / make_asm.bat | NxUtil_MbomFlow.Build / NxUtil_MbomFlow_Build.bat |
| NxClose / close.bat | NxUtil_MbomFlow.Close / NxUtil_MbomFlow_Close.bat |
