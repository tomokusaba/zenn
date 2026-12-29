FROM maven:3.10.3-eclipse-temurin-27-resolute AS build
WORKDIR /src
COPY pom.xml .
COPY src src
RUN mvn -q -DskipTests package

FROM eclipse-temurin:27.0.1.1_4-jre-resolute
WORKDIR /app
COPY --from=build /src/target/api-1.0.0.jar app.jar
ENTRYPOINT ["java","-jar","app.jar"]
