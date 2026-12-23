.PHONY: demo stop reset install api web openapi build lint format test e2e

demo: ## Start the app with demo data
	@./deploy/make-env.sh
	docker compose up --build --detach --wait app
	@. ./.env && echo "" && echo "ClaimsDesk is ready: http://localhost:$$PORT" \
	  && echo "Adjuster: dana@claimsdesk.example" \
	  && echo "Manager:  helen@claimsdesk.example" \
	  && echo "Admin:    tom@claimsdesk.example" \
	  && echo "Password: $$DEMO_PASSWORD"

stop: ## Stop the app and keep its data
	docker compose down

reset: ## Stop the app and delete its data
	docker compose down --volumes

install: ## Get everything needed to work on the code
	dotnet tool restore
	dotnet restore --locked-mode
	npm --prefix src/web ci
	npm --prefix tests/e2e ci

DEV_DB = Host=localhost;Port=5433;Database=claimsdesk;GSS Encryption Mode=Disable

api: ## Run the API from source on port 5080, with the demo database
	@./deploy/make-env.sh
	docker compose --file compose.yaml --file compose.dev.yaml up --detach --wait db
	@. ./.env && ConnectionStrings__Default="$(DEV_DB);Username=claimsdesk_owner;Password=$$DB_OWNER_PASSWORD" \
	  Seed__DemoData=true Seed__DemoPassword="$$DEMO_PASSWORD" \
	  dotnet run --project src/ClaimsDesk.Api -- migrate
	@. ./.env && ConnectionStrings__Default="$(DEV_DB);Username=claimsdesk_app;Password=$$DB_APP_PASSWORD" \
	  dotnet watch --project src/ClaimsDesk.Api

web: ## Run the web app from source, using the API from `make api`
	npm --prefix src/web run dev

openapi: ## Update the API description and the frontend types after an API change
	ConnectionStrings__Default=Host=unused dotnet run --project src/ClaimsDesk.Api --no-launch-profile -- \
	  openapi $(CURDIR)/openapi/v1.json
	npm --prefix src/web run gen:api

build:
	npm --prefix src/web run build
	dotnet build

lint:
	dotnet format --verify-no-changes
	npm --prefix src/web run lint
	npm --prefix tests/e2e run lint

format:
	dotnet format
	npm --prefix src/web run format
	npm --prefix tests/e2e run format

test: ## Unit, API and frontend tests. The API tests need Docker.
	dotnet test
	npm --prefix src/web test

e2e: ## Browser tests against a fresh copy of the app on port 8099
	./tests/e2e/run.sh
