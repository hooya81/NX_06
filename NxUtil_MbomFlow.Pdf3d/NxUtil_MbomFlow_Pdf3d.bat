@echo off
rem ============================================================
rem  업체코드별 3D PDF 생성 - NxUtil_Pdf3dFlow
rem    NxUtil_Pdf3dFlow_Build.bat <ITEM_ID> <REV> <PATH> <MAINNAME> <WBSCODE> <STATUS>
rem    예) NxUtil_Pdf3dFlow_Build.bat A1234 A "D:\WORK\A1234" STOCKER W001 rfq
rem  읽는 파일 : <PATH>\<ITEM_ID>@@<WBSCODE>.txt  (한 줄 = 품번 업체코드)
rem  원본 어셈블리 : <PATH>\<ITEM_ID>.prt
rem  결과 PDF : <PATH>\<MAINNAME>-<STATUS>-<WBSCODE><업체코드>.pdf
rem  STATUS : rfq 또는 po
rem ============================================================

if "%~6"=="" (
    echo 사용법: NxUtil_Pdf3dFlow_Build.bat ^<ITEM_ID^> ^<REV^> ^<PATH^> ^<MAINNAME^> ^<WBSCODE^> ^<STATUS^>
    exit /b 9
)

if "%UGII_BASE_DIR%"=="" (
    echo UGII_BASE_DIR 환경변수가 없습니다. NX 설치 경로를 확인하세요.
    exit /b 8
)

rem 화면 없는 별도 NX 세션으로 실행 (NX 설치 + 라이선스 필요)
"%~dp0NxUtil_Pdf3dFlow.Build.exe" "%~1" "%~2" "%~3" "%~4" "%~5" "%~6"
exit /b %ERRORLEVEL%
