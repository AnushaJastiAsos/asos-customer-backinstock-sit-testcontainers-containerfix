Feature: BackInStock API

  @requires-api
  Scenario: API Container Healthcheck
    # Validates that API container starts successfully and responds to health checks
    # This confirms the containerized infrastructure is working correctly
    And I am making a http 'GET' request to '/healthcheck' with headers
      | Header            | Value                               |
      | TraceParentHeader | 65df999e-3a49-458b-b8de-db850514ae1 |
    When The request is sent
    Then http response code 200 is returned    