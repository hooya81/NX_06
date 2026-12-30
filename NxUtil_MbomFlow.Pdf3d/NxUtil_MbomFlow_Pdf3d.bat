@echo off
rem 실행이 끝나면 명령 창을 자동으로 닫음 [exit /b 대신 exit 사용]
rem ============================================================
rem  업체코드별 3D PDF 생성 - NxUtil_MbomFlow
rem    NxUtil_MbomFlow_Pdf3d.bat [ITEM_ID] [REV] [PATH] [MAINNAME] [WBSCODE] [STATUS]
rem    예: NxUtil_MbomFlow_Pdf3d.bat A1234 A "D:\WORK\A1234" STOCKER W001 rfq
rem  읽는 파일 : [PATH]\[ITEM_ID]@@[WBSCODE].txt  [한 줄 = 품번 업체코드]
rem  원본 어셈블리 : [PATH]\[ITEM_ID].prt
rem  결과 PDF : [PATH]\[MAINNAME]-[STATUS]-[WBSCODE][업체코드].pdf
rem  STATUS : rfq 또는 po
rem  3D PDF 템플릿 : 이 bat 파일과 같은 폴더의 Master_3DPDF_A0.prt
rem  종료 코드 : 0 성공, 1 처리 오류, 8 NX 경로 없음, 9 인자 부족, 10 인자 없음
rem ============================================================

rem 인자를 하나도 넣지 않은 경우
if "%~1"=="" (
    echo 인자가 없습니다. ITEM_ID REV PATH MAINNAME WBSCODE STATUS 6개를 넣어 주세요.
    echo 예: NxUtil_MbomFlow_Pdf3d.bat A1234 A "D:\WORK\A1234" STOCKER W001 rfq
    exit 10
)

rem 인자가 6개보다 적은 경우
if "%~6"=="" (
    echo 사용법: NxUtil_MbomFlow_Pdf3d.bat [ITEM_ID] [REV] [PATH] [MAINNAME] [WBSCODE] [STATUS]
    exit 9
)

if "%UGII_BASE_DIR%"=="" (
    echo UGII_BASE_DIR 환경변수가 없습니다. NX 설치 경로를 확인하세요.
    exit 8
)

rem 실행 중인 NX[Core dll 설치]가 있으면 그 NX 에서 생성, 없으면 화면 없는 별도 NX 세션으로 생성
rem 3D PDF 템플릿 경로 [bat 파일이 있는 폴더]
set TEMPLATE=%~dp0Master_3DPDF_A0.prt

"%~dp0NxUtil_MbomFlow.Pdf3d.exe" "%~1" "%~2" "%~3" "%~4" "%~5" "%~6" "%TEMPLATE%"
exit %ERRORLEVEL%
