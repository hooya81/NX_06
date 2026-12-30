@echo off
rem 실행이 끝나면 명령 창을 자동으로 닫음 [exit /b 대신 exit 사용]
rem ============================================================
rem  txt 행렬 정보로 NX 어셈블리[MBOM] 생성 - NxUtil_MbomFlow
rem    NxUtil_MbomFlow_Build.bat [ITEM_ID] [REV] [PATH] [NAME]
rem    예: NxUtil_MbomFlow_Build.bat A1234 A "D:\WORK\A1234" "STOCKER FRAME"
rem  읽는 파일 : [PATH]\[ITEM_ID].txt
rem  저장 파일 : [PATH]\[ITEM_ID].prt
rem  종료 코드 : 0 성공, 1 처리 오류, 8 NX 경로 없음, 9 인자 부족, 10 인자 없음
rem ============================================================

rem 인자를 하나도 넣지 않은 경우
if "%~1"=="" (
    echo 인자가 없습니다. ITEM_ID REV PATH NAME 4개를 넣어 주세요.
    echo 예: NxUtil_MbomFlow_Build.bat A1234 A "D:\WORK\A1234" "STOCKER FRAME"
    exit 10
)

rem 인자가 4개보다 적은 경우
if "%~4"=="" (
    echo 사용법: NxUtil_MbomFlow_Build.bat [ITEM_ID] [REV] [PATH] [NAME]
    exit 9
)

if "%UGII_BASE_DIR%"=="" (
    echo UGII_BASE_DIR 환경변수가 없습니다. NX 설치 경로를 확인하세요.
    exit 8
)

rem 실행 중인 NX[DocWatch 설치]가 있으면 그 NX 에서 생성, 없으면 화면 없는 별도 NX 세션으로 생성
"%~dp0NxUtil_MbomFlow.Build.exe" "%~1" "%~2" "%~3" "%~4"
exit %ERRORLEVEL%
