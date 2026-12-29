using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using KKChat_API.Models;
using KKChat_API.Models.Masters;
using Microsoft.Extensions.Configuration;

namespace KKChat_API.Interfaces.Masters
{
    public interface IMaster
    {
        //Task<decimal> Insert_Update(decimal? id, mEventMaster item);
        //Task<int> Delete(decimal Id);
        //Task<decimal> Count(string search);
        //Task<mEventMaster> GetById(decimal Id);
        Task<List<object>> ListAll(string ListFor, decimal Id = 0, string IdFieldName = "Id");

    }
}
