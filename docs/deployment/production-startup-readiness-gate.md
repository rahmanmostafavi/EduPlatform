# Production startup readiness gate

The API deliberately refuses to start when the hosting environment is Production until the identity infrastructure is production-ready.

The guard validates all of the following before the host is built:

- ConnectionStrings:EduPlatform is present.
- Authentication:SigningKey is present and contains at least 32 UTF-8 bytes.
- Authentication:Issuer and Authentication:Audience are present.
- Distributed SQL-backed OTP persistence and a production OTP delivery provider are implemented and registered.

The last condition is currently **not satisfied**. Student and teacher OTP services are still registered with process-local in-memory storage, and no production delivery provider is registered by the infrastructure layer. A configuration switch must not be used to bypass this gate. Production deployment therefore remains blocked until the distributed OTP implementation, atomic pair verification, durable throttling, and real delivery adapter are completed and tested.

Development and test environments retain their existing startup behavior. This gate does not claim that development OTP storage is suitable for multiple API instances.
