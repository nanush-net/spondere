namespace Spondere.Client.Policy;

/// <summary>One valid stream approval.</summary>
/// <remarks>
/// An approval records the operation it covers, the identity that approved it, and the reference the approval is
/// filed under. The client process stamps the approving identity from the authenticated session; the browser never
/// asserts identity.
/// </remarks>
internal sealed class ApprovalRecord
{
    /// <summary>Creates an approval record.</summary>
    /// <param name="operationIdentity">Identity of the operation the approval covers.</param>
    /// <param name="approvedBy">Id of the user who approved the operation.</param>
    /// <param name="approvalRef">Reference the approval is filed under.</param>
    internal ApprovalRecord(string operationIdentity, string approvedBy, string approvalRef)
    {
        OperationIdentity = operationIdentity;
        ApprovedBy = approvedBy;
        ApprovalRef = approvalRef;
    }

    /// <summary>Identity of the operation the approval covers.</summary>
    /// <remarks>
    /// An exact-match string minted from the evaluated call. An arriving call
    /// whose identity equals this value is covered by the approval. The record
    /// stores the value and does not interpret it.
    /// </remarks>
    internal string OperationIdentity { get; }

    /// <summary>Id of the user who approved the operation, as a string.</summary>
    /// <remarks>
    /// The client process stamps the id from the authenticated session. The
    /// value is the user id in its standard string form. The browser never
    /// asserts identity.
    /// </remarks>
    internal string ApprovedBy { get; }

    /// <summary>The Approval Reference in the approval store, the approval is filed under.</summary>
    internal string ApprovalRef { get; }
}
