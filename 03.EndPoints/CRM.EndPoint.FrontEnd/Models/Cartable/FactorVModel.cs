using System;

namespace CRM.EndPoint.FrontEnd.Models.Cartable {
    public class FactorVModel {
        public FilterVModel FModel { get; set; }
        public Guid? CustomerId { get; set; }
        public int PassType { get; set; }
        public bool IncludeExternal { get; set; }
    }
}