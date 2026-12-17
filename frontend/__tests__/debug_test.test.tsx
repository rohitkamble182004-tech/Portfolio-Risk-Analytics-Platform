import React from "react";
import { render, screen, waitFor } from "@testing-library/react";
import { authApi } from "../services/authApi";
import RegisterPage from "../pages/register";

describe("debug", () => {
  it("checks RegisterPage rendering with spy and waitFor", async () => {
    // Set up the mock BEFORE rendering
    jest.spyOn(authApi, "registrationStatus").mockResolvedValue({
      registrationOpen: false,
      inviteRequired: false,
    });
    
    render(<RegisterPage />);
    
    // Wait for the registration status to be checked
    await waitFor(() => {
      // This should trigger re-render after useEffect
    });
    
    // Check the mode heading
    const modeHeading = screen.getByRole("heading", { 
      name: /create owner account|create account|registration/i 
    });
    console.log("mode heading:", modeHeading?.textContent);
    
    // Check the status text
    try {
      const statusText = screen.getByText(/registration is currently closed/i);
      console.log("statusText exists: true");
    } catch (e) {
      console.log("statusText exists: false");
    }
    
    // Check the token
    console.log("token:", localStorage.getItem("risklens_token"));
    
    // Check if registrationStatus was called
    console.log("mock calls:", (authApi.registrationStatus as jest.Mock).mock?.calls?.length);
  });
});
