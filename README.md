# nx_06

## NxAsmBuild
txt 행렬 정보로 NX 어셈블리 생성 (sepython2.py 의 C# NX 버전, 단독 exe)
- `make_asm.bat <ITEM_ID> <REV> <PATH> <NAME>`

## NxClose
NX 종료
- `close.bat 0` : 열린 문서를 저장하지 않고 종료
- `close.bat 1` : 열린 문서가 있으면 건너뜀, 없으면 종료

### NxPartWatch.dll 설치 (열린 문서 확인용, 필수)
NX 2606(Designcenter)은 창 제목에 파일명이 나오지 않아, NX 안에서 열린 파트 목록을 기록하는 dll 을 사용합니다.

1. 폴더 생성 : 예) `C:\NX_CUSTOM\startup`
2. 빌드된 `NxPartWatch.dll` 을 위 `startup` 폴더에 복사
3. 환경변수 `UGII_USER_DIR = C:\NX_CUSTOM` 설정 (이미 쓰는 사용자 폴더가 있으면 그 폴더의 `startup` 에 복사)
4. NX 재시작 → `%TEMP%\NxPartWatch\<NX PID>.txt` 파일이 생기면 정상
