@echo off
rem ============================================================
rem  txt 행렬 정보로 NX 어셈블리(MBOM) 생성 - NxUtil_MbomFlow
rem    mbomflow_build.bat <ITEM_ID> <REV> <PATH> <NAME>
rem    예) mbomflow_build.bat A1234 A "D:\WORK\A1234" "STOCKER FRAME"
rem  읽는 파일 : <PATH>\<ITEM_ID>.txt
rem  저장 파일 : <PATH>\<ITEM_ID>.prt
rem ============================================================

if "%~4"=="" (
    echo 사용법: mbomflow_build.bat ^<ITEM_ID^> ^<REV^> ^<PATH^> ^<NAME^>
    exit /b 9
)

if "%UGII_BASE_DIR%"=="" (
    echo UGII_BASE_DIR 환경변수가 없습니다. NX 설치 경로를 확인하세요.
    exit /b 8
)

rem NX 화면 없이 실행 (NX 설치 + 라이선스 필요, run_managed.exe 사용 안 함)
"%~dp0NxUtil_MbomFlow.Build.exe" "%~1" "%~2" "%~3" "%~4"
exit /b %ERRORLEVEL%
