# nx_06

## 폴더 구성
| 폴더 | 내용 |
|---|---|
| `NxPartWatch` | 공용 dll — 열린 문서 기록/조회(PartWatch, DocCount), 어셈블리 생성(AsmBuilder) |
| `NxAsmBuild` | `NxAsmBuild.exe` + `make_asm.bat` — 인자를 받아 `AsmBuilder.make_asm()` 호출 |
| `NxClose` | `NxClose.exe` + `close.bat` — `DocCount.get_doc_count()` 로 확인 후 NX 종료 |

두 솔루션 모두 `NxPartWatch` 프로젝트를 포함하며, 빌드 시 `NxPartWatch.dll` 이 exe 옆에 복사됩니다.

## NxPartWatch.dll 함수
- `AsmBuilder.make_asm(ITEM_ID, REV, PATH, NAME)` : `<PATH>\<ITEM_ID>.txt` 를 읽어 `<PATH>\<ITEM_ID>.prt` 생성 (0 = 성공, 1 = 실패)
- `DocCount.get_doc_count(pid)` : 열린 문서 수 (-1 = 확인 불가)
- `DocCount.get_doc_list(pid)` : 열린 문서 경로 목록
- `PartWatch.Startup()` : NX 시작 시 자동 호출 — 열린 문서를 `%TEMP%\NxPartWatch\<PID>.txt` 에 기록

## 사용법
- `make_asm.bat <ITEM_ID> <REV> <PATH> <NAME>`
- `close.bat 0` : 열린 문서를 저장하지 않고 NX 종료
- `close.bat 1` : 열린 문서가 있으면 건너뜀, 없으면 종료

## NX 에 NxPartWatch.dll 설치 (close 의 열린 문서 확인용)
1. 폴더 생성 : 예) `C:\NX_CUSTOM\startup`
2. 빌드된 `NxPartWatch.dll` 을 위 `startup` 폴더에 복사
3. 환경변수 `UGII_USER_DIR = C:\NX_CUSTOM` 설정 (이미 쓰는 사용자 폴더가 있으면 그 폴더의 `startup` 에 복사)
4. NX 재시작 → `%TEMP%\NxPartWatch\<NX PID>.txt` 파일이 생기면 정상
