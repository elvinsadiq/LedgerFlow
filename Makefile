.PHONY: restore build test format lint run up down docker-build

restore:
	dotnet restore LedgerFlow.sln --locked-mode

build:
	dotnet build LedgerFlow.sln -c Release -warnaserror --no-restore

test:
	dotnet test LedgerFlow.sln -c Release

format:
	dotnet format LedgerFlow.sln

lint:
	dotnet format LedgerFlow.sln --verify-no-changes --no-restore

run:
	dotnet run --project src/LedgerFlow.Api

up:
	docker compose up --build -d

down:
	docker compose down -v

docker-build:
	docker build -t ledgerflow-api:local .
