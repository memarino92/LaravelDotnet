# Queue exception contract port status

Queue exception factories and family alignment are in progress. The existing .NET worker already creates job-specific errors, but the native factory surface and timeout inheritance still need implementation.

The `queue-exceptions` fixture runs both original `QueueExceptionTest` methods unchanged. Actual Laravel factories produce the errors; strict original assertions verify the resolved job name in the message and exact job identity before normalization.

Four additional native observations cover max-attempts and timeout factories plus subclasses. They record the resulting subtype, message, job identity and membership in both exception families. Native timeout errors are also max-attempts errors. Inherited native factories preserve the called subtype.

The CLR work must preserve existing constructors and worker behavior while adding the factory APIs, aligning inheritance and documenting the .NET adaptation for subtype creation. Worker timeout/failure integration and package verification remain necessary before merge.
