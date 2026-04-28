using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;


namespace CTKPreventOfficerCreateBook
{
    public class Validation : IPlugin
    {
        private const string WorkOrderEntityName = "msdyn_workorder";
        private const string BookingEntityName = "bookableresourcebooking";
        private const string WorkOrderLookupOnBooking = "msdyn_workorder";

        private const string CreatedByRoleName = "CTK-Mobile-Technician";
        private const string CurrentUserRoleName = "CTK-Mobile-Officer";

        public void Execute(IServiceProvider serviceProvider)
        {
            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            ITracingService tracing =
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IOrganizationServiceFactory serviceFactory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            IOrganizationService service =
                serviceFactory.CreateOrganizationService(context.UserId);

            try
            {
                if (!string.Equals(context.MessageName, "Create", StringComparison.OrdinalIgnoreCase))
                    return;

                if (!string.Equals(context.PrimaryEntityName, BookingEntityName, StringComparison.OrdinalIgnoreCase))
                    return;

                if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is Entity))
                    return;

                Entity target = (Entity)context.InputParameters["Target"];

                if (context.Depth > 1)
                    return;

                if (!target.Contains(WorkOrderLookupOnBooking))
                {
                    tracing.Trace("Booking does not contain msdyn_workorder. Validation skipped.");
                    return;
                }

                EntityReference workOrderRef = target.GetAttributeValue<EntityReference>(WorkOrderLookupOnBooking);
                if (workOrderRef == null)
                {
                    tracing.Trace("Work Order reference is null. Validation skipped.");
                    return;
                }

                tracing.Trace("Work Order Id: {0}", workOrderRef.Id);
                tracing.Trace("Current User Id (InitiatingUserId): {0}", context.InitiatingUserId);

                Entity workOrder = service.Retrieve(
                    WorkOrderEntityName,
                    workOrderRef.Id,
                    new ColumnSet("createdby", "msdyn_name")
                );

                EntityReference createdByRef = workOrder.GetAttributeValue<EntityReference>("createdby");
                string workOrderName = workOrder.GetAttributeValue<string>("msdyn_name");

                if (createdByRef == null)
                {
                    tracing.Trace("Work Order createdby is null. Validation skipped.");
                    return;
                }

                bool isWorkOrderCreatedByMobileTech = UserHasRole(service, createdByRef.Id, CreatedByRoleName, tracing);
                bool isCurrentUserMobileOfficer = UserHasRole(service, context.InitiatingUserId, CurrentUserRoleName, tracing);

                tracing.Trace("Is Work Order creator CTK-Mobile-Tech? {0}", isWorkOrderCreatedByMobileTech);
                tracing.Trace("Is current user CTK-Mobile-Officer? {0}", isCurrentUserMobileOfficer);

                if (isWorkOrderCreatedByMobileTech && isCurrentUserMobileOfficer)
                {
                    string creatorName = createdByRef.Name ?? "the creator";

                    throw new InvalidPluginExecutionException(
                        $"Booking creation is not allowed. This Work Order '{workOrderName}' was created by '{creatorName}'."
                    );
                }
            }
            catch (InvalidPluginExecutionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                tracing.Trace("PreventBookingCreateByOfficerIfWorkOrderCreatedByTech Error: {0}", ex.ToString());
                throw new InvalidPluginExecutionException(
                    "An error occurred while validating booking creation."
                );
            }
        }

        private bool UserHasRole(IOrganizationService service, Guid userId, string roleName, ITracingService tracing)
        {
            QueryExpression query = new QueryExpression("role")
            {
                ColumnSet = new ColumnSet("name"),
                TopCount = 1
            };

            query.Criteria.AddCondition("name", ConditionOperator.Equal, roleName);

            LinkEntity userRoleLink = new LinkEntity(
                "role",
                "systemuserroles",
                "roleid",
                "roleid",
                JoinOperator.Inner
            );

            userRoleLink.LinkCriteria.AddCondition("systemuserid", ConditionOperator.Equal, userId);

            query.LinkEntities.Add(userRoleLink);

            EntityCollection result = service.RetrieveMultiple(query);

            bool hasRole = result.Entities.Count > 0;
            tracing.Trace("User {0} has role '{1}' = {2}", userId, roleName, hasRole);

            return hasRole;
        }
    }
}
