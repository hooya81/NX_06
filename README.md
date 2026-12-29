# NxUtil_MbomFlow

행렬 정보(txt)로 NX MBOM(어셈블리)을 만들고, 마지막에 NX 를 종료하는 흐름의 도구 모음입니다.
솔루션 : `NxUtil_MbomFlow.sln` (프로젝트 4개)

![파일 관계 workflow](docs/NxUtil_MbomFlow_workflow.png)

## 프로젝트 구성
| 프로젝트 | 종류 | 내용 |
|---|---|---|
| `NxUtil_MbomFlow.Core` | dll | 공용 함수 — MBOM 생성(MbomBuilder), 3D PDF 생성(Pdf3dBuilder), 열린 문서 기록(DocWatch) / 조회(DocCount) |
| `NxUtil_MbomFlow.Build` | exe + `NxUtil_MbomFlow_Build.bat` | 실행 중인 NX 가 있으면 그 NX 에서, 없으면 별도 세션에서 `make_mbom()` 실행 |
| `NxUtil_MbomFlow.Pdf3d` | exe + `NxUtil_MbomFlow_Pdf3d.bat` | 실행 중인 NX 가 있으면 그 NX 에서, 없으면 별도 세션에서 `Pdf3dBuilder.make_pdf3d()` 실행 (업체코드별 3D PDF) |
| `NxUtil_MbomFlow.Close` | exe + `NxUtil_MbomFlow_Close.bat` | `DocCount.get_doc_count()` 로 확인 후 NX 종료 |

빌드하면 각 exe 옆에 `NxUtil_MbomFlow.Core.dll` 과 bat 이 복사됩니다.

## NxUtil_MbomFlow.Core.dll 함수
- `MbomBuilder.make_mbom(ITEM_ID, REV, PATH, NAME)` : `<PATH>\<ITEM_ID>.txt` 를 읽어 `<PATH>\<ITEM_ID>.prt` 생성 (0 = 성공, 1 = 실패)
  - txt 한 줄 : `prt 경로 [TAB] (사용 안 함) [TAB] 4x4 행렬 16개` — 0~2 X축, 4~6 Y축, 8~10 Z축, 원점 12~14 (또는 3·7·11). 원점은 m 단위로 보고 ×1000 (`gd_UNIT_SCALE`)
- `NxPipe.run_mbom(pid, ITEM_ID, REV, PATH, NAME, out log)` : 실행 중인 NX 에 MBOM 생성 요청 (0 = 성공, 1 = 실패, -1 = NX 응답 없음)
- `NxPipe.run_pdf3d(pid, ITEM_ID, REV, PATH, MAINNAME, WBSCODE, STATUS, out log)` : 실행 중인 NX 에 3D PDF 생성 요청 (0 = 성공, 1 = 실패, -1 = NX 응답 없음)
- `DocCount.get_doc_count(pid)` : NX 에 파이프로 물어봐 열린 문서 수 반환 (2초 안에 응답 없으면 -1)
- `DocCount.get_doc_list(pid)` : 열린 문서 경로 목록
- `DocWatch.Startup()` : NX 시작 시 자동 호출 — 파이프(`NxUtil_MbomFlow_<PID>`)로 요청을 받음
  - 요청 이름은 처리하는 클래스.함수 이름 (`NxPipe.gs_REQ_` 상수)
  - `NxUtil_MbomFlow.DocCount.get_doc_count` : 열린 문서 목록 응답
  - `NxUtil_MbomFlow.MbomBuilder.make_mbom` : 현재 NX 세션(메인 스레드)에서 `make_mbom()` 실행, 결과 어셈블리는 저장 후 닫고 사용자 파트는 닫지 않음
  - `NxUtil_MbomFlow.Pdf3dBuilder.make_pdf3d` : 현재 NX 세션(메인 스레드)에서 `make_pdf3d()` 실행, 업체별 어셈블리만 열고 닫으며 끝나면 원래 화면 복원

## 사용법
- `NxUtil_MbomFlow_Build.bat <ITEM_ID> <REV> <PATH> <NAME>`
- `NxUtil_MbomFlow_Close.bat 0` : 열린 문서를 저장하지 않고 NX 종료
- `NxUtil_MbomFlow_Close.bat 1` : 열린 문서가 있으면 건너뜀, 없으면 종료

## 이미지 / PDF 함수 (Pdf3dBuilder)
- `save_fit_png_a0(prt, png)` : 파트를 Fit → 화면 PNG → A0 가로 PNG (실행 중인 NX 에서만)
- `save_png_pdf_a0(png, pdf)` : PNG 를 A0 가로 한 장 PDF 로 저장 (PdfSharp 1.50.5147 — 저장소 `lib/PdfSharp/PdfSharp.dll` 직접 참조, NuGet 불필요)
- NX 안에서 호출하려면 startup 폴더에 `PdfSharp.dll` 도 Core dll 과 함께 복사

## NX 에 Core dll 설치 (Close 의 문서 확인, Build 의 실행 중인 NX 사용에 필요)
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


## 3D PDF (NxUtil_MbomFlow_Pdf3d.bat)
company_code_3dpdf_create.py 의 NX 버전입니다.

- `NxUtil_MbomFlow_Pdf3d.bat <ITEM_ID> <REV> <PATH> <MAINNAME> <WBSCODE> <STATUS>` (STATUS : rfq / po)
- 읽는 파일 : `<PATH>\<ITEM_ID>@@<WBSCODE>.txt` — 한 줄 = `품번 업체코드`
- 원본 어셈블리 : `<PATH>\<ITEM_ID>.prt`
- 업체별 어셈블리 : `<PATH>\<업체코드>-<WBSCODE>.prt` (원본 복사 후 그 업체 품번이 이름에 들어간 부품만 남김)
- 결과 PDF : `<PATH>\<MAINNAME>-<STATUS>-<WBSCODE><업체코드>.pdf`
- txt 에 유닛 품번(ITEM_ID) 한 줄만 있으면 부품 삭제 없이 3D PDF 생성

### 3D PDF 설정
- 템플릿 : `NxUtil_MbomFlow_Pdf3d.bat` 과 같은 폴더의 `Master_3DPDF_A0.prt` (bat 의 `TEMPLATE` 변수, exe 7번째 인자로 전달)
- `gs_VIEWPORT_LABEL` / `gs_VIEWPORT_VIEW` : 템플릿 뷰포트 이름과 표시할 모델 뷰 (현재 `Viewport1` / `Back`)
- TDP 게시는 NX 라이선스 `nx_tdp` 필요 — 시작할 때 라이선스를 먼저 잡아 보고, 없으면 복사·삭제 전에 종료(종료 코드 1)
