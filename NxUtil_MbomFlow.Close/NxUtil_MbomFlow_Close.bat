@echo off
rem ============================================================
rem  NX 종료 배치 - NxUtil_MbomFlow
rem    NxUtil_MbomFlow_Close.bat 0 : 열린 문서를 저장하지 않고 NX 종료
rem    NxUtil_MbomFlow_Close.bat 1 : 열린 문서가 있으면 저장하지 않고 종료, 없으면 정상 종료 (확인 불가 시 건너뜀)
rem  ※ 열린 문서 확인은 NX 에 NxUtil_MbomFlow.Core.dll 이 로드되어 있어야 함 (README 참고)
rem  종료 코드(ERRORLEVEL)
rem    0 = 종료함, 1 = 확인 불가로 건너뜀, 2 = NX 없음, 9 = 인자 오류
rem ============================================================

if "%~1"=="" (
    echo 사용법: NxUtil_MbomFlow_Close.bat 0^|1
    exit /b 9
)

rem 이 배치 파일과 같은 폴더의 NxUtil_MbomFlow.Close.exe 실행
"%~dp0NxUtil_MbomFlow.Close.exe" %*
exit /b %ERRORLEVEL%
