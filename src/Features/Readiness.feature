Feature: Readiness
  As a SIT suite
  I want a basic readiness check
  So that we can prove the containerised environment starts

  @readiness
  Scenario: WireMock is reachable
    Given WireMock is running
    Then WireMock should respond to a health check
