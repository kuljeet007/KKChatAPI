FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY ["KKChat_API/KKChat_API.csproj", "KKChat_API/"]
RUN dotnet restore "KKChat_API/KKChat_API.csproj"
COPY . .
WORKDIR "/src/KKChat_API"
RUN dotnet publish "KKChat_API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
COPY --from=build /app/publish .
RUN mkdir -p /app/ChatMedia
ENTRYPOINT ["dotnet", "KKChat_API.dll"]
